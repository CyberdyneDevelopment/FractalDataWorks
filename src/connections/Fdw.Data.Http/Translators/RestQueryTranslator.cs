using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Http.Results;
using Fdw.MessageLogging;
using Fdw.Results;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
namespace Fdw.Data.Http;

/// <summary>
/// Translates QueryCommand to REST API GET request (HttpRequestMessage).
/// </summary>
[ExcludeFromCodeCoverage] // Excluded: requires HTTP connections
public sealed class RestQueryTranslator : IDataCommandTranslator<HttpRequestMessage>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RestQueryTranslator"/> class.
    /// </summary>
    public RestQueryTranslator()
    {
    }

    /// <inheritdoc/>
    /// <remarks>Derived from this translator's fully qualified type name, like every type option's id.</remarks>
    public int Id { get; } = OptionId.DeriveInt(typeof(RestQueryTranslator).FullName!);

    /// <inheritdoc/>
    public string Name => "RestQuery";

    /// <inheritdoc/>
    public string Category => DomainName;

    /// <inheritdoc/>
    public string DomainName => "Http";

    /// <summary>
    /// Translates a QueryCommand to an HttpRequestMessage (GET request).
    /// </summary>
    /// <param name="command">The data command to translate.</param>
    /// <returns>An HttpRequestMessage configured as a GET request.</returns>
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public static HttpRequestMessage Translate(IDataCommand command)
    {
        return new HttpRequestMessage(HttpMethod.Get, string.Empty);
    }

    /// <summary>
    /// Translates a QueryCommand to an HttpRequestMessage with container metadata.
    /// </summary>
    [ReturnsResultCodeRange(90002, 90003)]
    [ReturnsResultCodes(20001, 62040, 91010)]
    public Task<Result<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // A claim (FDW-9487) needs a query that holds the rows it reads until its unit ends, which this kind does not have: refused, never read plainly.
            var claim = QueryClaims.Refused(command, container.Name, "REST", logger.ForOwner<RestQueryTranslator>());
            if (claim.IsFailure || claim.IsCancelled)
                return Task.FromResult(claim.PassUp<HttpRequestMessage>());

            if (command is IQueryCommand read && OtherContainerReads.First(read.Filter, read.Joins) is { } other)
            {
                return Task.FromResult<Result<HttpRequestMessage>>(Failure.From(DataHttpResultCodes.ByName("UnsupportedRelatedRead"), logger, ResultDetails.Create("ContainerName", container.Name, "RelatedContainer", other)));
            }

            // Why a failure and not the container's name: the path is the resource's address (FDW-3580).
            if (container.Path?.PathValue is not { Length: > 0 } path)
            {
                return Task.FromResult<Result<HttpRequestMessage>>(Failure.From(DataHttpResultCodes.ByName("ContainerPathMissing"), logger, ResultDetails.Create().With("ContainerName", container.Name)));
            }

            var request = new HttpRequestMessage(HttpMethod.Get, path);

            // Add headers if needed
            request.Headers.Add("Accept", "application/json");

            return Task.FromResult(Result<HttpRequestMessage>.Succeeded(request));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<HttpRequestMessage>>(Failure.From(DataHttpResultCodes.ByName("QueryTranslationFailed"), logger, ResultDetails.Create().With("ErrorMessage", ex.Message)));
        }
    }
}
