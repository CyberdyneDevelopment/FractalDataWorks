using Fdw.Data.RowSources.Abstractions;
using System.IO;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Http.Abstractions;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions;
using Fdw.Services.Connections.Http.Abstractions.Results;
using Fdw.Services.Connections.Http.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Http.Protocols;

/// <summary>
/// Base class for SOAP protocol implementations.
/// </summary>
/// <remarks>
/// <para>
/// This base class handles common SOAP concerns:
/// <list type="bullet">
/// <item><description>SOAP envelope construction</description></item>
/// <item><description>WS-Security header integration</description></item>
/// <item><description>Fault detection and error mapping</description></item>
/// <item><description>Response body extraction</description></item>
/// </list>
/// </para>
/// <para>
/// Derived classes override virtual methods to customize:
/// <list type="bullet">
/// <item><description><see cref="BuildSoapBody"/> - Build service-specific body content</description></item>
/// <item><description><see cref="GetSoapAction"/> - Determine the SOAPAction header value</description></item>
/// <item><description><see cref="ExtractResultFromBody"/> - Extract results from SOAP body</description></item>
/// </list>
/// </para>
/// <para>
/// The SOAP message creation sequence:
/// <code>
/// 1. BuildSoapBody()           → Service-specific body content (virtual)
/// 2. WrapInEnvelope()          → SOAP:Envelope with Body
/// 3. ApplySecurity()           → WS-Security header + signing (if configured)
/// 4. BuildHttpRequest()        → POST with SOAPAction header
/// </code>
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage] // Abstract base requiring HTTP infrastructure - tested through integration tests
public abstract class SoapProtocolBase : HttpProtocolBase
{
    /// <summary>
    /// Gets the SOAP version for this protocol.
    /// </summary>
    public abstract SoapVersion Version { get; }

    /// <inheritdoc/>
    /// <remarks>A SOAP request names its operation after the command type (or carries a pre-built body), so it maps any command.</remarks>
    public override bool Maps(string commandType) => true;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoapProtocolBase"/> class.
    /// </summary>
    /// <param name="name">The name of the protocol.</param>
    /// <param name="description">The description of the protocol.</param>
    /// <param name="contentType">The content type for SOAP requests.</param>
    protected SoapProtocolBase(string name, string description, string contentType)
        : base(name, description, contentType)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override async Task<Result<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            // The body holds the operation and the input, never a write's filter (FDW-10328).
            if (RefuseUnsentWriteRows(command, container, context.LoggerFactory.CreateLogger<SoapProtocolBase>()) is { IsSuccess: false } unsent)
                return unsent.PassUp<HttpRequestMessage>();

            // Step 1: Build the SOAP body content (service-specific)
            var bodyResult = await BuildSoapBody(command, container, context, cancellationToken).ConfigureAwait(false);
            if (!bodyResult.HasSucceeded(out var bodyValue))
            {
                return bodyResult.PassUp<HttpRequestMessage>();
            }

            // Step 2: Wrap in SOAP envelope
            var envelope = WrapInEnvelope(bodyValue!, context);

            // Step 3: Apply WS-Security if configured
            var securityType = (context.Configuration as HttpConnectionConfigurationBase)?.AuthenticationType;
            if (!string.IsNullOrEmpty(securityType) && !string.Equals(securityType, "None", StringComparison.OrdinalIgnoreCase))
            {
                var securityResult = await ApplySecurity(envelope, context, cancellationToken).ConfigureAwait(false);
                if (!securityResult.HasSucceeded(out var securityValue))
                {
                    return securityResult.PassUp<HttpRequestMessage>();
                }
                envelope = securityValue!;
            }

            // Step 4: Build HTTP request
            var endpoint = GetRequestPath(command, container, context);
            if (!endpoint.HasSucceeded(out var endpointValue))
            {
                return endpoint.PassUp<HttpRequestMessage>();
            }

            var request = new HttpRequestMessage(HttpMethod.Post, endpointValue!)
            {
                Content = new StringContent(envelope.ToString(), Encoding.UTF8, DefaultContentType)
            };

            // Add SOAPAction header
            var soapAction = GetSoapAction(command, container, context);
            if (!string.IsNullOrEmpty(soapAction))
            {
                request.Headers.Add("SOAPAction", $"\"{soapAction}\"");
            }

            return Result<HttpRequestMessage>.Succeeded(request);
        }
        catch (Exception ex)
        {
            return Failure.From(
                HttpResultCodes.ByName("SoapRequestBuildFailed"), context.LoggerFactory.CreateLogger<SoapProtocolBase>(),
                ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 119999)]
    [ReturnsResultCodeRange(130000, 159999)]
    public override async Task<Result<object?>> ProcessResponse(
        HttpResponseMessage response,
        IStorageContainer container,
        Type resultType,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(content))
        {
            // For SOAP, empty response on success status is unusual but possible
            if (response.IsSuccessStatusCode)
            {
                return Result<object?>.NoValue();
            }
            return Failure.From(
                HttpResultCodes.ByName("SoapHttpError"), context.LoggerFactory.CreateLogger<SoapProtocolBase>(),
                ResultDetails.Create()
                    .With("StatusCode", (int)response.StatusCode)
                    .With("ReasonPhrase", response.ReasonPhrase ?? HttpPlaceholders.NoReasonPhrase));
        }

        XDocument doc;
        try
        {
            doc = XDocument.Parse(content);
        }
        catch (Exception ex)
        {
            return Failure.From(
                HttpResultCodes.ByName("SoapResponseParseFailed"), context.LoggerFactory.CreateLogger<SoapProtocolBase>(),
                ResultDetails.Create().With("ErrorMessage", ex.Message));
        }

        // Check for SOAP fault (can occur even with HTTP 200)
        var faultResult = CheckForSoapFault(doc, context.LoggerFactory.CreateLogger<SoapProtocolBase>());
        if (!faultResult.IsSuccess)
        {
            return faultResult.PassUp<object?>();
        }

        // Extract body element
        var body = ExtractSoapBody(doc);
        if (body is null)
        {
            return Failure.From(HttpResultCodes.ByName("SoapMissingBody"), context.LoggerFactory.CreateLogger<SoapProtocolBase>());
        }

        // Delegate to virtual method for service-specific extraction
        return await ExtractResultFromBody(body, resultType, context, cancellationToken).ConfigureAwait(false);
    }

    #region Virtual Extension Points for Derived Classes

    /// <summary>
    /// Builds the SOAP body content for the request.
    /// </summary>
    /// <remarks>
    /// Override this method to build service-specific body content. One that puts a write's filter in the body also overrides
    /// <see cref="HttpProtocolBase.SendsWriteRows"/>; until it does, a write with a filter is refused before this is called.
    /// For example, ERCOT would build its RequestMessage XML here.
    /// </remarks>
    /// <param name="command">The data command being translated.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The body content as an XElement.</returns>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Task<Result<XElement>> BuildSoapBody(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        // Default: the body element is the operation the command's metadata names. Without one there is no element to
        // build: the command type is not a SOAP operation (FDW-3580).
        if (command.Metadata.GetValueOrDefault("Operation") is not string { Length: > 0 } operationName)
        {
            return Task.FromResult<Result<XElement>>(Failure.From(
                HttpResultCodes.ByName("SoapOperationMissing"), context.LoggerFactory.CreateLogger<SoapProtocolBase>(),
                ResultDetails.Create().With("CommandType", command.CommandType)));
        }

        var body = new XElement(operationName);

        // Add command input data if present
        if (command is IDataCommandWithInput commandWithInput && commandWithInput.InputData is not null)
        {
            // Serialize input data as child elements
            // This is a simplified implementation - real usage would need proper XML serialization
            body.Add(new XElement("Data", RequestInput(command, commandWithInput)!.ToString()));
        }

        return Task.FromResult(Result<XElement>.Succeeded(body));
    }

    /// <summary>
    /// Gets the SOAPAction header value for the request.
    /// </summary>
    /// <param name="command">The data command being translated.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <returns>The SOAPAction value, or null for no header.</returns>
    protected virtual string? GetSoapAction(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context)
    {
        // Use the configured pattern or the operation name
        var pattern = (context.Configuration as HttpConnectionConfigurationBase)?.Soap?.SoapActionPattern;
        if (!string.IsNullOrEmpty(pattern))
        {
            return pattern
                .Replace("{operation}", command.CommandType, StringComparison.Ordinal)
                .Replace("{container}", container.Name, StringComparison.Ordinal);
        }

        return command.Metadata.GetValueOrDefault("SoapAction") as string;
    }

    /// <summary>
    /// Extracts the result from the SOAP body element.
    /// </summary>
    /// <remarks>
    /// Override this method to handle service-specific response formats.
    /// For example, ERCOT would extract from ResponseMessage/Payload here.
    /// </remarks>
    /// <param name="body">The SOAP body element.</param>
    /// <param name="resultType">The expected result type.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The extracted result.</returns>
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    [ReturnsResultCodeRange(130000, 159999)]
    protected virtual Task<Result<object?>> ExtractResultFromBody(
        XElement body,
        Type resultType,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        // Default: return body as string if that's the expected type
        if (resultType == typeof(string))
        {
            return Task.FromResult(Result<object?>.Succeeded(body.ToString()));
        }

        if (resultType == typeof(XElement))
        {
            return Task.FromResult(Result<object?>.Succeeded(body));
        }

        // For other types, try to deserialize the first child element
        var firstChild = body.Elements().FirstOrDefault();
        if (firstChild is null)
        {
            return Task.FromResult(Result<object?>.NoValue());
        }

        // Return as string for now - full implementation would use XML serialization
        return Task.FromResult(Result<object?>.Succeeded(firstChild.ToString()));
    }

    #endregion

    #region SOAP Envelope Handling

    /// <summary>
    /// Wraps content in a SOAP envelope.
    /// </summary>
    protected XDocument WrapInEnvelope(XElement bodyContent, HttpProtocolContext context)
    {
        var envelope = new XElement(Version.EnvelopeNamespace + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soap", Version.EnvelopeNamespace),
            new XElement(Version.EnvelopeNamespace + "Header"),
            new XElement(Version.EnvelopeNamespace + "Body", bodyContent));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), envelope);
    }

    /// <summary>
    /// Extracts the Body element from a SOAP envelope.
    /// </summary>
    protected XElement? ExtractSoapBody(XDocument doc)
    {
        return doc.Root?
            .Element(Version.EnvelopeNamespace + "Body");
    }

    /// <summary>
    /// Checks for SOAP fault in the response.
    /// </summary>
    /// <param name="doc">The response envelope.</param>
    /// <param name="logger">The logger a fault is written to.</param>
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    [ReturnsResultCodeRange(130000, 159999)]
    protected virtual Result CheckForSoapFault(XDocument doc, ILogger logger)
    {
        var body = doc.Root?.Element(Version.EnvelopeNamespace + "Body");
        var fault = body?.Element(Version.EnvelopeNamespace + "Fault");

        if (fault is null)
        {
            return Result.Succeeded();
        }

        // Why read by version: SOAP 1.1 and 1.2 shape a fault differently, and this protocol speaks one of them, so
        // its own version says where the code and text are, not a try of one shape and then the other (FDW-3580).
        var ns = Version.EnvelopeNamespace;
        var (faultCode, faultString) = Version.Equals(SoapVersion.Soap11)
            ? (fault.Element("faultcode")?.Value, fault.Element("faultstring")?.Value)
            : (fault.Element(ns + "Code")?.Element(ns + "Value")?.Value, fault.Element(ns + "Reason")?.Element(ns + "Text")?.Value);

        return Failure.From(
            HttpResultCodes.ByName("SoapFault"), logger,
            ResultDetails.Create()
                .With("FaultCode", faultCode ?? HttpPlaceholders.NoFaultCode)
                .With("FaultString", faultString ?? HttpPlaceholders.NoFaultString));
    }

    /// <summary>
    /// Applies WS-Security to the SOAP envelope.
    /// </summary>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual async Task<Result<XDocument>> ApplySecurity(
        XDocument envelope,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        var securityType = (context.Configuration as HttpConnectionConfigurationBase)?.AuthenticationType;
        if (string.IsNullOrEmpty(securityType))
        {
            return Result<XDocument>.Succeeded(envelope);
        }

        var processor = SoapSecurityProcessors.ByName(securityType);
        if (processor == SoapSecurityProcessors.NotFound)
        {
            return Failure.From(
                HttpResultCodes.ByName("UnknownSecurityType"), context.LoggerFactory.CreateLogger<SoapProtocolBase>(),
                ResultDetails.Create().With("SecurityType", securityType));
        }

        return await processor.Process(envelope, Version, context, cancellationToken).ConfigureAwait(false);
    }

    #endregion

    // Why (FDW-3823): the protocol base knows no format; every protocol that reads a response as rows reads through the format types.
    /// <inheritdoc />
    protected override bool HasRowReaderForFormat(IStorageContainer container)
        => FormatRowReaders.Has(container);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result<IRowSourceReader?> TryCreateRowReader(IStorageContainer container, Stream content)
        => FormatRowReaders.Create(container, content);
}
