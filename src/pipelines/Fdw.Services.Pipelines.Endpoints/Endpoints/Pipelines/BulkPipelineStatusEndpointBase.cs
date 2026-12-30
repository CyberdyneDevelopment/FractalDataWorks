using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Pipelines;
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
    protected BulkPipelineStatusEndpointBase(ILogger<BulkPipelineStatusEndpointBase> logger, IConfigurationGatewayProvider configurationGateways)
    {
        EndpointLogger = logger;
        _configurationGateways = configurationGateways;
    }


    private static string PlatformConfigurationConnection => PlatformConnection.Name;

    /// <summary>
    /// Gets the gateway onto the platform's own configuration store.
    /// </summary>
    // The platform's own rows are read through the configuration gateway onto that store, never the request-facing
    // Main gateway (FDW-1068): Main runs whatever data store a request names, and these rows are not a request's to name.
    protected IDataGateway DataGateway
    {
        get
        {
            var found = _configurationGateways.Get(PlatformConfigurationConnection);
            return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
                ? gateway
                : throw new InvalidOperationException(
                    $"No configuration gateway is available for connection '{PlatformConfigurationConnection}'. It must be declared in the host's configurationSchema.json. Reason: {found.NoValueReason().Message}",
                    new UnsuccessfulResultException(found.PassUp()));
        }
    }

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<BulkPipelineStatusEndpointBase> EndpointLogger { get; }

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
    /// A pipeline is executing when a run of it is in the state Running (FDW-8711); the run and the pipeline are compared by the pipeline's Id (FDW-10850).
    /// A read that fails, of the pipelines or of the runs, is answered with its own code and status: an empty list would tell the caller there are no
    /// pipelines when they could not be read.
    /// </remarks>
    public override async Task HandleAsync(CancellationToken ct)
    {
        OnFetchingBulkStatus();

        var pipelines = await ReadPipelines(ct).ConfigureAwait(false);
        if (!pipelines.HasSucceeded(out var pipelinesValue) || pipelinesValue is not { } rows)
        {
            OnPipelineFetchFailed("pipe.Pipeline", pipelines.CurrentMessage ?? string.Empty);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(pipelines, HttpContext)).ConfigureAwait(false);
            return;
        }

        // A caller that reaches no tenant is refused, as in the run history.
        var reach = await PipelineExecutionHistory.ReachOf(HttpContext.RequestServices, EndpointLogger, ct).ConfigureAwait(false);
        if (!reach.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(reach, HttpContext)).ConfigureAwait(false);
            return;
        }

        var running = await ReadRunningPipelines(ct).ConfigureAwait(false);
        if (!running.HasSucceeded(out var runningValue) || runningValue is not { } executing)
        {
            OnPipelineFetchFailed("ops.ExecutionItem", running.CurrentMessage ?? string.Empty);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(running, HttpContext)).ConfigureAwait(false);
            return;
        }

        var statuses = rows.Select(row => WithExecuting(MapToStatusInfo(row), executing.Contains(row.Id))).ToList();
        PipelineEndpointLog<BulkPipelineStatusEndpointBase>.StatusRead(EndpointLogger, statuses.Count, statuses.Count(s => s.IsExecuting));
        OnBulkStatusRetrieved(statuses.Count);

        await Send.OkAsync(new BulkPipelineStatusResponse { Pipelines = statuses }, ct).ConfigureAwait(false);
    }

    // The rows of the pipelines the caller may see, as the list of pipelines reads them: no implementation is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PipelineStatusRecord>>> ReadPipelines(CancellationToken ct)
    {
        var read = await Resolve<PipelineServiceConfigurationProvider>().ReadEveryRecord<DomainConfiguration>(ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } pipelines)
            return read.PassUp<IReadOnlyList<PipelineStatusRecord>>();

        List<PipelineStatusRecord> rows = [];
        foreach (var pipeline in pipelines.Where(pipeline => !string.IsNullOrWhiteSpace(pipeline.Name)))
        {
            if (string.IsNullOrEmpty(pipeline.Implementation))
                return Failure.From(PipelineEndpointLog<BulkPipelineStatusEndpointBase>.PipelineMissingKind(EndpointLogger, pipeline.Name));

            rows.Add(new PipelineStatusRecord(pipeline.Id, pipeline.Name, pipeline.Implementation));
        }

        return Result<IReadOnlyList<PipelineStatusRecord>>.Succeeded(rows);
    }

    // The Ids of the pipelines that have a run in the state Running, among the runs the caller reaches. A name is not enough: two tenants may have a pipeline of one name.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlySet<Guid>>> ReadRunningPipelines(CancellationToken ct)
    {
        var read = await Resolve<IExecutionTracker>().Running(ExecutionItemTypes.Job, null, ct).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is not { } runs
            ? read.PassUp<IReadOnlySet<Guid>>()
            : Result<IReadOnlySet<Guid>>.Succeeded(
                runs.Where(run => run.State.Id == ExecutionStateTypes.Running.Id).Select(run => run.SubjectId).OfType<Guid>().ToHashSet());
    }

    // Set after the mapping, so a derived mapping keeps what it maps and the executing state is the store's.
    private static PipelineStatusInfo WithExecuting(PipelineStatusInfo status, bool executing)
    {
        status.IsExecuting = executing;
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
