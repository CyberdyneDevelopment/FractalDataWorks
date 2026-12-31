using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Extensions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The inner writer of a run's records (FDW-9639): writes each record of <see cref="IPipelineRunRecords"/> to the run's execution item and its row in the
/// metrics table, in the run's DI scope. A record that cannot be written is logged with its own line and the next one is written.
/// </summary>
internal sealed class PipelineRunRecords : IPipelineRunRecords
{
    private const string EtlContainerName = "PipelineExecution";
    private const string EtlSchemaPath = "etl";
    private const string Actor = "EtlServer";

    private readonly IExecutionTracker _tracker;
    private readonly IDataGatewayProvider _dataGateways;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly ILogger<PipelineRunRecords> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunRecords"/> class.</summary>
    /// <param name="tracker">The run's execution records.</param>
    /// <param name="dataGateways">Writes the run's row in the metrics table.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store the metrics table is in.</param>
    /// <param name="logger">The logger.</param>
    internal PipelineRunRecords(IExecutionTracker tracker, IDataGatewayProvider dataGateways, IHostPipelineRuns pipelineRuns, ILogger<PipelineRunRecords>? logger = null)
    {
        _tracker = tracker;
        _dataGateways = dataGateways;
        _pipelineRuns = pipelineRuns;
        _logger = logger ?? NullLogger<PipelineRunRecords>.Instance;
    }

    /// <inheritdoc />
    /// <remarks>A record that cannot be written is logged, not fatal: the run is already accepted and the entries only describe it.</remarks>
    public async Task GivenParameters(Guid executionId, string pipelineName, IReadOnlyDictionary<string, object?> given, CancellationToken cancellationToken = default)
    {
        var recorded = await _tracker.RecordEvent(
            executionId, RunParameterEntries.EventType, "Parameters the run was given", given, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (recorded.IsFailure)
        {
            // The run is accepted; the entries only describe it.
            recorded.LogAndEnd(reason => PipelineRunStartLog<PipelineRunRecords>.RunParametersNotRecorded(_logger, pipelineName, executionId, reason.Message));
        }
    }

    /// <inheritdoc />
    public async Task Running(Guid executionId, DateTimeOffset startedAt, bool isTriggered, CancellationToken cancellationToken = default)
    {
        if ((isTriggered || await Moved(executionId, ExecutionStateTypes.Triggered, "Pipeline execution triggered", cancellationToken).ConfigureAwait(false))
            && await Moved(executionId, ExecutionStateTypes.Initialized, "Pipeline execution initializing", cancellationToken).ConfigureAwait(false)
            && await Moved(executionId, ExecutionStateTypes.Running, "Pipeline execution started", cancellationToken).ConfigureAwait(false))
        {
            await StampStarted(executionId, startedAt, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    /// <remarks>Why the kind is recorded on the run (FDW-3862): an evaluation counts the failures that are not transient, and reads them from the run, not from its text.</remarks>
    public async Task FailureKind(Guid executionId, Result failure, CancellationToken cancellationToken = default)
    {
        var kind = RunFailureClassification.Of(failure);
        var recorded = await _tracker
            .RecordEvent(executionId, RunFailureClassification.Event, kind.Describe(), kind.ToEventData(), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (recorded.IsFailure)
        {
            // The run has failed already; its end is recorded next.
            recorded.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRecords>.FailureKindNotRecorded(_logger, executionId, reason.Message));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Why the metrics row's outcome stops nothing (FDW-7033): it is the run's second record. A write that cannot be made or that fails is logged with its code, and
    /// the run's end is still recorded on its execution item.
    /// </remarks>
    public async Task Ended(PipelineRunEnd end, CancellationToken cancellationToken = default)
    {
        await WriteMetricsRow(_dataGateways, _pipelineRuns, _logger, end.ExecutionId, new ExecutionUpdateRecord
        {
            Status = end.Success ? "Succeeded" : "Failed",
            CompletedAt = end.CompletedAt,
            RecordsExtracted = end.RecordsExtracted,
            RecordsLoaded = end.RecordsLoaded,
            RecordsFailed = end.RecordsFailed,
            DurationMs = end.DurationMs,
            ErrorMessage = end.ResultMessage,
        }).ConfigureAwait(false);

        var completed = await _tracker.Complete(end.ExecutionId, end.Success, end.ResultCode, end.ResultMessage, cancellationToken).ConfigureAwait(false);
        if (!completed.IsSuccess)
        {
            // The run has ended, and the writer has no caller to tell.
            completed.LogAndEnd(reason => EtlLog<PipelineRunRecords>.CompletionRecordFailed(_logger, end.ExecutionId, reason.Message));
        }
    }

    /// <summary>
    /// Writes the run's row in the metrics table. A host that names no operational store has no row to write, and a failed write is logged too: neither stops the
    /// end of the run (FDW-7033).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="dataGateways">The gateways the row is written through.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store the metrics table is in.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="updateRecord">What the row states.</param>
    /// <returns>A task that completes when the row is written or its failure logged.</returns>
    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    internal static async Task WriteMetricsRow<TOwner>(IDataGatewayProvider dataGateways, IHostPipelineRuns pipelineRuns, ILogger<TOwner> logger, Guid executionId, ExecutionUpdateRecord updateRecord)
    {
        if (pipelineRuns.OperationalConnection is not { Length: > 0 } etlDataStore)
        {
            EtlLog<TOwner>.MetricsRowStoreNotNamed(logger, executionId);
            return;
        }

        var updateCommand = Update.In<ExecutionUpdateRecord>(EtlContainerName)
            .DataStore(etlDataStore)
            .Path(EtlSchemaPath)
            .Where("Id", executionId)
            .Value(updateRecord);

        var updateResult = await dataGateways.ByName(DataGatewayNames.HostServices).Execute<int>(updateCommand, CancellationToken.None).ConfigureAwait(false);
        if (!updateResult.IsSuccess)
        {
            // The row is the second record of the run; the end is still recorded on its execution item.
            updateResult.LogAndEnd(reason => EtlLog<TOwner>.MetricsUpdateFailed(logger, executionId, reason.Message));
        }
    }

    // One move of the run's state; a move that is refused is logged, and the moves after it are not made.
    private async Task<bool> Moved(Guid executionId, IExecutionStateType state, string message, CancellationToken cancellationToken)
    {
        var moved = await _tracker.TransitionState(executionId, state, message, Actor, cancellationToken).ConfigureAwait(false);
        if (!moved.IsSuccess)
        {
            // The run goes on without the moves after this one.
            moved.LogAndEnd(reason => EtlLog<PipelineRunRecords>.StateTransitionStepFailed(_logger, executionId, state.Name, reason.Message));
        }

        return moved.IsSuccess;
    }

    // Why here and not at enqueue: the metrics row is written when the run is queued, and a queued run has not started. StartedAt is the moment the run reached
    // Running, taken when the run made the call; the row's CreateDate is metadata.
    private async Task StampStarted(Guid executionId, DateTimeOffset startedAt, CancellationToken cancellationToken)
    {
        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } etlDataStore)
        {
            EtlLog<PipelineRunRecords>.MetricsRowStoreNotNamed(_logger, executionId);
            return;
        }

        var updateCommand = Update.In<ExecutionStartRecord>(EtlContainerName)
            .DataStore(etlDataStore)
            .Path(EtlSchemaPath)
            .Where("Id", executionId)
            .Value(new ExecutionStartRecord
            {
                Status = ExecutionStateTypes.Running.Name,
                StartedAt = startedAt,
            });

        var updateResult = await _dataGateways.ByName(DataGatewayNames.HostServices).Execute<int>(updateCommand, cancellationToken).ConfigureAwait(false);
        if (!updateResult.IsSuccess)
        {
            // The row is the second record of the run; the run goes on.
            updateResult.LogAndEnd(reason => EtlLog<PipelineRunRecords>.MetricsUpdateFailed(_logger, executionId, reason.Message));
        }
    }
}
