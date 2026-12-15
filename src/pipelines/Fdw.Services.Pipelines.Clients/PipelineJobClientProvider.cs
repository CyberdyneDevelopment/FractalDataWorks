using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Clients.Logging;
using Fdw.Web.Clients.Abstractions.Registration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Clients;

/// <summary>
/// Gives the <see cref="IPipelineJobClient"/> over a named HTTP connection, or over the connection this host's PipelineJobDispatch row names.
/// </summary>
/// <remarks>
/// The connection is read before the client is given, so a name the platform does not hold, or a connection that is not an HTTP connection with
/// an address, is a failed result with its message rather than a client that cannot send. The client's address and handlers are those of
/// <see cref="ApiEndpointRegistration.ConfigureApiHttpClient"/>, configured by <see cref="PipelineJobHttpClientOptions"/>.
/// </remarks>
public sealed class PipelineJobClientProvider : IPipelineJobClientProvider
{
    private readonly IServiceProvider _services;
    private readonly IHttpClientFactory _httpClients;
    private readonly IPipelineJobDispatchConfigurationProvider? _dispatch;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<PipelineJobClientProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineJobClientProvider"/> class.</summary>
    /// <param name="services">The service provider the connections are read through.</param>
    /// <param name="httpClients">The HTTP client factory.</param>
    /// <param name="dispatch">Reads this host's PipelineJobDispatch row; none on a host with no server tier, which has no default connection.</param>
    /// <param name="loggerFactory">The logger factory the clients log through.</param>
    public PipelineJobClientProvider(
        IServiceProvider services,
        IHttpClientFactory httpClients,
        IPipelineJobDispatchConfigurationProvider? dispatch,
        ILoggerFactory? loggerFactory = null)
    {
        _services = services;
        _httpClients = httpClients;
        _dispatch = dispatch;
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        _logger = _loggerFactory.CreateLogger<PipelineJobClientProvider>();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IPipelineJobClient>> Get(string connectionName, CancellationToken cancellationToken = default)
    {
        var http = await HttpClientOver(connectionName, cancellationToken).ConfigureAwait(false);
        return http.IsFailure || http.Value is not { } client
            ? http.ToNewResult<IPipelineJobClient>()
            : GenericResult<IPipelineJobClient>.Success(new PipelineJobHttpClient(client, _loggerFactory.CreateLogger<PipelineJobHttpClient>()));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IPipelineJobClient>> GetDefault(CancellationToken cancellationToken = default)
    {
        var connectionName = await DefaultConnectionName(cancellationToken).ConfigureAwait(false);
        return connectionName.IsFailure || connectionName.Value is not { } name
            ? connectionName.ToNewResult<IPipelineJobClient>()
            : await Get(name, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<HttpClient>> GetDefaultHttpClient(CancellationToken cancellationToken = default)
    {
        var connectionName = await DefaultConnectionName(cancellationToken).ConfigureAwait(false);
        return connectionName.IsFailure || connectionName.Value is not { } name
            ? connectionName.ToNewResult<HttpClient>()
            : await HttpClientOver(name, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<string>> DefaultConnectionName(CancellationToken cancellationToken)
    {
        if (_dispatch is null)
            return GenericResult<string>.Failure(PipelineJobClientLog.DispatchNotOnThisHost(_logger));

        var row = await _dispatch.GetCurrent(cancellationToken).ConfigureAwait(false);
        if (row.IsFailure || row.Value is not { } dispatch)
            return row.ToNewResult<string>();

        PipelineJobClientLog.DefaultConnectionRead(_logger, dispatch.DefaultConnectionName);
        return GenericResult<string>.Success(dispatch.DefaultConnectionName);
    }

    private async Task<IGenericResult<HttpClient>> HttpClientOver(string connectionName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connectionName))
            return GenericResult<HttpClient>.Failure(PipelineJobClientLog.ConnectionNameMissing(_logger));

        var endpoint = await ApiEndpointRegistration.ReadDeclaredEndpoint(connectionName, _services, cancellationToken).ConfigureAwait(false);
        if (endpoint.IsFailure || endpoint.Value is not { } address)
            return endpoint.ToNewResult<HttpClient>();

        PipelineJobClientLog.ClientGiven(_logger, connectionName, address);
        return GenericResult<HttpClient>.Success(_httpClients.CreateClient(PipelineJobHttpClientOptions.ClientName(connectionName)));
    }
}
