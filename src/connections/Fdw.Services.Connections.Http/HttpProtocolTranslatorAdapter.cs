using System;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Http.Abstractions;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Http;

/// <summary>
/// Adapter that wraps an IHttpProtocol to implement IDataCommandTranslator.
/// </summary>
/// <remarks>
/// <para>
/// This adapter bridges the protocol pattern with the translator pattern used by ConnectionBase.
/// It delegates translation to the protocol while providing the additional context (secrets, configuration)
/// that the protocol needs.
/// </para>
/// <para>
/// The adapter is created by HttpConnection and holds:
/// <list type="bullet">
/// <item><description>The protocol instance (Rest, Soap11, Soap12, etc.)</description></item>
/// <item><description>The protocol context (configuration + resolved secrets)</description></item>
/// </list>
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
public sealed class HttpProtocolTranslatorAdapter : IDataCommandTranslator<HttpRequestMessage>
{
    private readonly IHttpProtocol _protocol;
    private readonly HttpProtocolContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpProtocolTranslatorAdapter"/> class.
    /// </summary>
    /// <param name="protocol">The HTTP protocol to delegate to.</param>
    /// <param name="context">The protocol context with configuration and resolved secrets.</param>
    public HttpProtocolTranslatorAdapter(IHttpProtocol protocol, HttpProtocolContext context)
    {
        _protocol = protocol;
        _context = context;
    }

    /// <inheritdoc/>
    public int Id => _protocol.Id;

    /// <inheritdoc/>
    public string Name => _protocol.Name;

    /// <inheritdoc/>
    public string Category => "Http";

    /// <inheritdoc/>
    public string DomainName => "Http";

    /// <summary>Gets whether the wrapped protocol maps a data command of the given type.</summary>
    /// <param name="commandType">The command type name.</param>
    /// <returns>True when the protocol turns that command type into a request.</returns>
    public bool Maps(string commandType) => _protocol.Maps(commandType);

    /// <inheritdoc/>
    /// <remarks>
    /// A Delete that does not state its rows (no filter, no soft delete, no AllRows) is refused here, before any protocol
    /// builds a request: every protocol is reached through this adapter, so no HTTP DELETE goes out without a condition by
    /// accident (FDW-3660).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is IFilterableCommand delete
            && string.Equals(command.CommandType, "Delete", StringComparison.Ordinal)
            && DeleteScope.Problem(delete) is { } problem)
        {
            return Task.FromResult<Result<HttpRequestMessage>>(Failure.From(DeleteScopeLog<HttpProtocolTranslatorAdapter>.Refused(logger.ForOwner<HttpProtocolTranslatorAdapter>(), container.Name, problem)));
        }

        // A protocol sends the whole record, so an update that states only some fields is refused, never sent as if it stated none (FDW-8698).
        if (string.Equals(command.CommandType, "Update", StringComparison.Ordinal) && UpdateScope.WholeRecordProblem(command) is { } wholeRecord)
        {
            return Task.FromResult<Result<HttpRequestMessage>>(Failure.From(UpdateScopeLog<HttpProtocolTranslatorAdapter>.Refused(logger.ForOwner<HttpProtocolTranslatorAdapter>(), container.Name, wholeRecord)));
        }

        // A claim (FDW-9487) needs a query that holds the rows it reads until its unit ends, which no HTTP protocol has: refused, never sent as a plain read.
        var claim = QueryClaims.Refused(command, container.Name, "HTTP", logger.ForOwner<HttpProtocolTranslatorAdapter>());
        if (claim.IsFailure || claim.IsCancelled)
            return Task.FromResult(claim.PassUp<HttpRequestMessage>());

        return _protocol.Translate(command, container, _context, cancellationToken);
    }
}
