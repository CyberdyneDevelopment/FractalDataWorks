using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Commands.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Endpoint to get status of all pipelines in a single call.
/// Solves N+1 problem for dashboard and nav menu.
/// </summary>
public abstract class BulkPipelineStatusEndpointBase : EndpointWithoutRequest<BulkPipelineStatusResponse>
{
    /// <summary>Initializes a new instance of the <see cref="BulkPipelineStatusEndpointBase"/> class.</summary>
        private readonly IConfigurationGatewayProvider _configurationGateways;

    /// <summary>Initializes a new instance of the <see cref="BulkPipelineStatusEndpointBase"/> class.</summary>
    protected BulkPipelineStatusEndpointBase(ILogger logger, IConfigurationGatewayProvider configurationGateways)
    {
        EndpointLogger = logger;
        _configurationGateways = configurationGateways;
    }


    private static string PlatformConfigurationConnection => PlatformConnection.Name;

    /// <summary>
    /// Gets the gateway onto the platform's own configuration store, where pipeline status rows live.
    /// </summary>
    // The platform's own rows are read through the configuration gateway onto that store, never the request-facing
    // Main gateway (FDW-1068): Main runs whatever data store a request names, and these rows are not a request's to name.
    protected IDataGateway DataGateway => _configurationGateways.Get(PlatformConfigurationConnection) is { IsSuccess: true, Value: { } gateway }
        ? gateway
        : throw new InvalidOperationException(
            $"No configuration gateway is available for connection '{PlatformConfigurationConnection}'. It must be declared in the host's configurationSchema.json.");

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/etl/pipelines/status");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get status of all pipelines";
            s.Description = "Returns the current status for all configured pipelines in a single call.";
        });
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A pipeline is executing when it has a run stored as Running in the operational store the run history reads (FDW-8711); it was answered false for
    /// every pipeline. A read that fails, of the pipelines or of the runs, is answered with its own code and status: an empty list would tell the caller
    /// there are no pipelines when they could not be read.
    /// </remarks>
    public override async Task HandleAsync(CancellationToken ct)
    {
        OnFetchingBulkStatus();

        var pipelines = await ReadPipelines(ct).ConfigureAwait(false);
        if (pipelines.IsFailure || pipelines.Value is not { } rows)
        {
            OnPipelineFetchFailed("etl.Pipeline", pipelines.CurrentMessage ?? string.Empty);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(pipelines, HttpContext)).ConfigureAwait(false);
            return;
        }

        // The run history's gateway onto the operational store, asked per request as the history route asks it, over the runs of the tenants the caller reaches.
        var reach = await PipelineExecutionHistory.ReachOf(HttpContext.RequestServices, EndpointLogger, ct).ConfigureAwait(false);
        if (reach.IsFailure || reach.Value is not { } scope)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(reach, HttpContext)).ConfigureAwait(false);
            return;
        }

        var running = await PipelineExecutionHistory.RunningPipelines(Resolve<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices), Resolve<IHostPipelineRuns>(), EndpointLogger, scope, ct).ConfigureAwait(false);
        if (running.IsFailure || running.Value is not { } names)
        {
            OnPipelineFetchFailed("etl.PipelineExecution", running.CurrentMessage ?? string.Empty);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(running, HttpContext)).ConfigureAwait(false);
            return;
        }

        var statuses = rows.Select(row => WithExecuting(MapToStatusInfo(row), names)).ToList();
        PipelineEndpointLog.StatusRead(EndpointLogger, statuses.Count, statuses.Count(s => s.IsExecuting));
        OnBulkStatusRetrieved(statuses.Count);

        await Send.OkAsync(new BulkPipelineStatusResponse { Pipelines = statuses }, ct).ConfigureAwait(false);
    }

    private async Task<IGenericResult<IReadOnlyList<PipelineStatusRecord>>> ReadPipelines(CancellationToken ct)
    {
        var gateway = _configurationGateways.Get(PlatformConfigurationConnection);
        if (gateway.IsFailure)
            return gateway.ToNewResult<IReadOnlyList<PipelineStatusRecord>>();

        if (gateway.Value is not { } platform)
            return GenericResult<IReadOnlyList<PipelineStatusRecord>>.Failure(PipelineEndpointLog.StatusGatewayMissing(EndpointLogger, PlatformConfigurationConnection));

        var read = await platform.Execute<IEnumerable<PipelineStatusRecord>>(
            new QueryCommand<PipelineStatusRecord>(), new DataStoreTarget(PlatformConfigurationConnection, "etl", "Pipeline"), ct).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<IReadOnlyList<PipelineStatusRecord>>();

        return read.Value is { } found
            ? GenericResult<IReadOnlyList<PipelineStatusRecord>>.Success(found.ToList())
            : GenericResult<IReadOnlyList<PipelineStatusRecord>>.Failure(PipelineEndpointLog.StatusPipelinesReturnedNoResult(EndpointLogger));
    }

    // Set after the mapping, so a derived mapping keeps what it maps and the executing state is the store's.
    private static PipelineStatusInfo WithExecuting(PipelineStatusInfo status, IReadOnlySet<string> running)
    {
        status.IsExecuting = running.Contains(status.Name);
        return status;
    }

    /// <summary>
    /// Maps a database record to a pipeline status info DTO. Whether the pipeline is executing is not on the platform row: HandleAsync sets it from the
    /// operational store after this mapping (FDW-8711).
    /// </summary>
    protected virtual PipelineStatusInfo MapToStatusInfo(PipelineStatusRecord record)
    {
        return new PipelineStatusInfo
        {
            Id = record.Id,
            Name = record.Name,
            PipelineType = record.PipelineType,
        };
    }

    /// <summary>Called when fetching bulk status. Override for custom logging.</summary>
    protected virtual void OnFetchingBulkStatus() { }

    /// <summary>Called when pipeline fetch fails. Override for custom logging.</summary>
    protected virtual void OnPipelineFetchFailed(string context, string error) { }

    /// <summary>Called when bulk status is retrieved. Override for custom logging.</summary>
    protected virtual void OnBulkStatusRetrieved(int count) { }

    /// <summary>
    /// Database record for pipeline status query.
    /// </summary>
    protected sealed record PipelineStatusRecord(Guid Id, string Name, string PipelineType);
}
