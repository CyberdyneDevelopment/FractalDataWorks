using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Extensions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Execution.Abstractions.OptionTypes;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling.Execution;

/// <summary>
/// Records a schedule's fire (FDW-9505): a ScheduleFire execution item through the execution tracker, and the schedule's history row through the data gateway.
/// </summary>
/// <remarks>
/// Why the history row is written here and not by each scheduler: the row is the framework's (<see cref="ScheduleExecutionRecord"/>) and so is the rule of
/// where it is kept (<see cref="ScheduleHistoryContainers"/>); the reference scheduler's job wrote it itself before. A write that fails is logged and answered,
/// and never stops the fire: the run it started is already on its way.
/// </remarks>
public sealed class ScheduleFireRecorder : IScheduleFireRecorder
{
    // The states a fire's item passes through to Running, in order: the tracker moves an item one valid step at a time.
    private static readonly IExecutionStateType[] ToRunning = [ExecutionStateTypes.Triggered, ExecutionStateTypes.Initialized, ExecutionStateTypes.Running];

    private readonly IExecutionTracker _tracker;
    private readonly IDataGatewayProvider _dataGateways;
    private readonly TimeProvider _time;
    private readonly ILogger<ScheduleFireRecorder> _logger;

    /// <summary>Initializes a new instance of the <see cref="ScheduleFireRecorder"/> class.</summary>
    /// <param name="tracker">Records the fire's execution item.</param>
    /// <param name="dataGateways">Writes the history row, through the host services' data gateway.</param>
    /// <param name="time">The clock the history row's end is read from.</param>
    /// <param name="logger">The logger.</param>
    public ScheduleFireRecorder(IExecutionTracker tracker, IDataGatewayProvider dataGateways, TimeProvider time, ILogger<ScheduleFireRecorder>? logger = null)
    {
        _tracker = tracker;
        _dataGateways = dataGateways;
        _time = time;
        _logger = logger ?? NullLogger<ScheduleFireRecorder>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<Guid?>> Opened(ScheduleFire fire, CancellationToken cancellationToken = default)
    {
        // Why a fire with no tenant opens nothing and is not an error: an execution item always belongs to a tenant, and the tracker refuses one
        // with none, so asking would fail on every fire of such a schedule. Its history row is still written when it closes.
        if (fire.TenantId is null)
        {
            ScheduleFireLog.FireNotTracked(_logger, fire.ScheduleName);
            return GenericResult<Guid?>.Success(null);
        }

        var dueAt = DueAt(fire);
        var created = await _tracker.CreateItem(
            ExecutionItemTypes.ScheduleFire,
            string.Concat(fire.ScheduleName, "_", dueAt.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)),
            fire.TenantId,
            subjectId: fire.ScheduleId,
            dueAt: dueAt,
            parentId: null,
            correlationId: null,
            triggerSource: fire.TriggerType,
            parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["ScheduleName"] = fire.ScheduleName,
                ["RetryAttempt"] = fire.RetryAttempt,
            },
            cancellationToken).ConfigureAwait(false);
        if (created.IsFailure || created.Value is not { } item)
        {
            return GenericResult.Caused(created, ScheduleFireLog.FireNotOpened(_logger, fire.ScheduleName, created.CurrentMessage ?? string.Empty)).ToNewResult<Guid?>();
        }

        foreach (var state in ToRunning)
        {
            var moved = await _tracker.TransitionState(item.Id, state, message: null, actor: fire.ExecutingHost, cancellationToken).ConfigureAwait(false);
            if (moved.IsFailure)
            {
                // Why the item is closed Failed: an item left before Running would be listed as a fire that never ended.
                await _tracker.Close(item.Id, ExecutionStateTypes.Failed, resultCode: null, resultMessage: moved.CurrentMessage, cancellationToken).ConfigureAwait(false);
                return GenericResult.Caused(moved, ScheduleFireLog.FireNotOpened(_logger, fire.ScheduleName, moved.CurrentMessage ?? string.Empty)).ToNewResult<Guid?>();
            }
        }

        ScheduleFireLog.FireOpened(_logger, fire.ScheduleName, item.Id, dueAt);
        return GenericResult<Guid?>.Success(item.Id);
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Closed(ScheduleFire fire, Guid? fireItemId, IProcessState outcome, IGenericResult? reason, CancellationToken cancellationToken = default)
    {
        IGenericResult closed = GenericResult.Success();
        if (fireItemId is { } itemId)
        {
            closed = ReferenceEquals(outcome, ProcessStates.NotFound)
                ? await CloseUnknown(fire, itemId, cancellationToken).ConfigureAwait(false)
                : await CloseItem(fire, itemId, outcome, reason, cancellationToken).ConfigureAwait(false);
        }

        var written = await WriteHistory(fire, outcome, reason, cancellationToken).ConfigureAwait(false);
        return written.IsFailure ? written : closed;
    }

    // Why the outcome is refused but the item is still closed (FDW-9524, Release-Supervisor 12-07): the NotFound state declares no close state (its
    // generated ClosesWith is null), so the outcome is refused. An item left open would read as a fire still running to the execution monitor and is never
    // reaped, so the item is closed Failed with the refusal's own code and text. The answer is the refusal; a failed close is answered as that instead.
    private async Task<IGenericResult> CloseUnknown(ScheduleFire fire, Guid itemId, CancellationToken cancellationToken)
    {
        var unknown = ScheduleFireLog.FireOutcomeUnknown(_logger, fire.ScheduleName, itemId);
        var closed = await _tracker.Close(itemId, ExecutionStateTypes.Failed, resultCode: unknown.Code, resultMessage: unknown.Message, cancellationToken).ConfigureAwait(false);
        return closed.IsFailure
            ? GenericResult.Caused(closed, ScheduleFireLog.FireNotClosed(_logger, fire.ScheduleName, itemId, closed.CurrentMessage ?? string.Empty))
            : GenericResult.Failure(unknown);
    }

    // Closes the fire's item with the state the outcome declares, and the code and text of why it failed when it did.
    private async Task<IGenericResult> CloseItem(ScheduleFire fire, Guid itemId, IProcessState outcome, IGenericResult? reason, CancellationToken cancellationToken)
    {
        var closed = await _tracker.Close(itemId, outcome.ClosesWith, resultCode: reason?.ReasonCode(), resultMessage: reason?.FailureReason().Message, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            return GenericResult.Caused(closed, ScheduleFireLog.FireNotClosed(_logger, fire.ScheduleName, itemId, closed.CurrentMessage ?? string.Empty));
        }

        ScheduleFireLog.FireClosed(_logger, fire.ScheduleName, itemId, outcome.ClosesWith.Name);
        return closed;
    }

    // The schedule's history row, as the reference scheduler's job wrote it before (FDW-902): read back by the scheduling service's history read.
    private async Task<IGenericResult> WriteHistory(ScheduleFire fire, IProcessState outcome, IGenericResult? reason, CancellationToken cancellationToken)
    {
        var completedAt = _time.GetUtcNow();
        var startedAt = new DateTimeOffset(DateTime.SpecifyKind(fire.ActualFireTime, DateTimeKind.Utc));
        var record = new ScheduleExecutionRecord
        {
            Name = string.Concat(fire.ScheduleName, "_", completedAt.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)),
            ScheduleName = fire.ScheduleName,
            PipelineName = fire.PipelineName,
            TriggerType = fire.TriggerType,
            RetryAttempt = fire.RetryAttempt,
            Status = outcome.Name,
            TriggeredAt = DueAt(fire),
            ScheduledFireTime = DueAt(fire),
            StartedAt = startedAt,
            CompletedAt = completedAt,
            DurationMs = (long)(completedAt - startedAt).TotalMilliseconds,
            ErrorMessage = reason?.FailureReason().Message,
            ExecutingHost = fire.ExecutingHost,
            ExecutingSlot = fire.ExecutingSlot,
        };

        var command = Insert.Into<ScheduleExecutionRecord>(ScheduleHistoryContainers.Of(fire.ScheduleContainerName))
            .DataStore(fire.DataStoreName)
            .Path(fire.PathName)
            .Value(record);

        // The scheduler's store may be the one the platform keeps its own rows in, which only a host service reaches (FDW-10819).
        var inserted = await _dataGateways.ByName(DataGatewayNames.HostServices).Execute<int>(command, cancellationToken).ConfigureAwait(false);
        if (inserted.IsFailure)
        {
            return GenericResult.Caused(inserted, ScheduleFireLog.HistoryNotWritten(_logger, fire.ScheduleName, inserted.CurrentMessage ?? string.Empty));
        }

        ScheduleFireLog.FireRecorded(_logger, fire.ScheduleName, DueAt(fire), outcome.Name);
        return GenericResult.Success();
    }

    private static DateTimeOffset DueAt(ScheduleFire fire) => new(DateTime.SpecifyKind(fire.ScheduledFireTime, DateTimeKind.Utc));
}
