using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Clients.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Clients.Providers;

/// <summary>Reads the PipelineJobDispatch domain rows and routes each to the implementation provider it names.</summary>
/// <remarks>
/// The row is the host's own, on its server tier: a missing or doubled row is a failed read with its message at the point of use, not a
/// value held from start.
/// </remarks>
[NotLimitedToTenant("The server has one set of these for all tenants.")]
public sealed class PipelineJobDispatchConfigurationProvider
    : DomainConfigurationProviderBase<IPipelineJobDispatchImplementationConfiguration>,
      IPipelineJobDispatchConfigurationProvider
{
    private readonly ILogger<PipelineJobDispatchConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineJobDispatchConfigurationProvider"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gatewayProvider">The configuration gateway provider.</param>
    /// <param name="dataStoreName">The data store holding the domain table.</param>
    /// <param name="pathName">The path holding the domain table.</param>
    /// <param name="containerName">The domain table.</param>
    public PipelineJobDispatchConfigurationProvider(
        ILogger<PipelineJobDispatchConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _logger = logger ?? NullLogger<PipelineJobDispatchConfigurationProvider>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IPipelineJobDispatchImplementationConfiguration>> GetCurrent(CancellationToken cancellationToken = default)
    {
        var rows = await Get(cancellationToken).ConfigureAwait(false);
        // A read that failed keeps its own code; only a read that answered with nothing is reported here.
        if (!rows.HasSucceeded(out var rowsValue))
        {
            return rows.PassUp<IPipelineJobDispatchImplementationConfiguration>();
        }

        if (rowsValue is not { } read)
        {
            return Failure.From(
                PipelineJobClientLog<PipelineJobDispatchConfigurationProvider>.DispatchUnreadable(_logger, rows.NoValueReason().Message));
        }

        return read.Count == 1
            ? Result<IPipelineJobDispatchImplementationConfiguration>.Succeeded(read[0])
            : Failure.From(PipelineJobClientLog<PipelineJobDispatchConfigurationProvider>.DispatchRowCount(_logger, read.Count));
    }
}
