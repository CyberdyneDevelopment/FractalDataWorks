using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations.Execution;

/// <summary>
/// The changes of a held item (FDW-9639): each is one transaction that neither reads the item nor the caller's tenants again, and writes its events in it.
/// </summary>
public sealed partial class ExecutionTrackingService
{
    private const string CreatedEvent = "Created";
    private const string StateChangeEvent = "StateChange";

    // The wait before a deadlock victim is written again is drawn between these, so that two writers do not meet again, and grows with each attempt.
    private const int ShortestWaitMs = 20;
    private const int LongestWaitMs = 120;

    // The most rows one insert of records takes: SQL Server takes 2,100 parameters in a request, and an item, the wider of the two records, is 18 of them.
    private const int MostRowsPerInsert = 100;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HeldExecutionItem>> Hold(Guid executionItemId, CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        var read = await GetItemToChange(executionItemId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<HeldExecutionItem>();

        return Result<HeldExecutionItem>.Succeeded(new HeldExecutionItem(new ExecutionItemRecord(readValue!), readValue!.TenantId, null));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HeldExecutionItem>> CreateItem(ExecutionItemStart start, HeldExecutionItem? parent, CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        if (StartRefusal(start, parent?.Item.ItemType) is { } refused)
            return Failure.From(refused);

        var tenant = parent is null
            ? await ResolveTenant(start.Name, start.TenantId, null, null, cancellationToken).ConfigureAwait(false)
            : HeldParentTenant(start, parent.Item.Id, parent.TenantId);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<HeldExecutionItem>();

        // A root, or the child of an item that hands its work on (a run a schedule's fire started, FDW-9505), is the root of its own tree.
        var poco = ExecutionItemRecord.StartPoco(
            start, parent?.Item.Id, parent is null || parent.Item.ItemType.HandsWorkOn ? start.Id : parent.Item.RootId, tenantValue);
        StartAt(poco, start);

        var written = await WriteWithEvents(
            poco.Id, FirstSequenceNumber, first => StartEvents(poco, start, first), (unit, token) => InsertItem(unit, poco, token), cancellationToken).ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue))
            return written.PassUp<HeldExecutionItem>();

        OperationsLog<ExecutionTrackingService>.ExecutionItemCreated(_logger, poco.Id, start.Name, start.ItemType.Name);
        return Result<HeldExecutionItem>.Succeeded(new HeldExecutionItem(new ExecutionItemRecord(poco), tenantValue, writtenValue));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HeldExecutionItem>> TransitionState(
        HeldExecutionItem item,
        IExecutionStateType newState,
        string? message = null,
        string? actor = null,
        CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        var held = item.Item.State;
        var valid = ValidateStateTransition(item.Item.Id, held, newState);
        if (!valid.IsSuccess)
            return valid.PassUp<HeldExecutionItem>();

        var poco = ExecutionItemRecord.PocoOf(item.Item, item.TenantId);
        poco.State = newState.Name;
        ApplyTimingFields(poco, newState);

        var moved = await Move(item, poco, held, TransitionSets, message, actor, cancellationToken).ConfigureAwait(false);
        if (moved.IsSuccess)
            OperationsLog<ExecutionTrackingService>.StateTransitionRecorded(_logger, poco.Id, held.Name, newState.Name);

        return moved;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HeldExecutionItem>> Close(
        HeldExecutionItem item,
        IExecutionStateType finalState,
        DateTimeOffset completedAt,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        if (!finalState.IsTerminal)
            return Failure.From(OperationsLog<ExecutionTrackingService>.StateIsNotTerminal(_logger, item.Item.Id, finalState.Name));

        if (completedAt == default)
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionEndTimeNotStated(_logger, item.Item.Id, finalState.Name));

        // Why nothing is written to an item that has already ended (FDW-6986): its result is the first end's.
        var held = item.Item.State;
        var valid = ValidateStateTransition(item.Item.Id, held, finalState);
        if (!valid.IsSuccess)
            return valid.PassUp<HeldExecutionItem>();

        var poco = ExecutionItemRecord.PocoOf(item.Item, item.TenantId);
        poco.State = finalState.Name;
        poco.ResultCode = resultCode;
        poco.ResultMessage = resultMessage;
        EndAt(poco, completedAt);

        var closed = await Move(item, poco, held, CloseSets, resultMessage, null, cancellationToken).ConfigureAwait(false);
        if (!closed.IsSuccess)
            return closed;

        if (finalState.IsSuccess)
            OperationsLog<ExecutionTrackingService>.ExecutionItemCompletedSuccess(_logger, poco.Id);
        else
            OperationsLog<ExecutionTrackingService>.ExecutionItemCompletedFailure(_logger, poco.Id, resultCode);

        await EmitTerminalNotifications(poco, finalState, finalState.IsSuccess, cancellationToken).ConfigureAwait(false);
        return closed;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HeldExecutionItem>> RecordEvents(
        HeldExecutionItem item,
        IReadOnlyList<ExecutionEventEntry> events,
        CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        if (events.Count == 0)
            return Result<HeldExecutionItem>.Succeeded(item);

        var id = item.Item.Id;
        var written = await WriteWithEvents(
            id,
            item.NextSequence,
            first => [.. events.Select((entry, index) => ExecutionEventRecord.CreatePoco(id, first + index, entry.EventType, null, null, entry.Message, entry.Data, entry.Actor))],
            null,
            cancellationToken).ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue))
            return written.PassUp<HeldExecutionItem>();

        OperationsLog<ExecutionTrackingService>.ExecutionEventsRecorded(_logger, id, events.Count, writtenValue - events.Count);
        return Result<HeldExecutionItem>.Succeeded(new HeldExecutionItem(item.Item, item.TenantId, NextOf(item, writtenValue)));
    }

    // What a create states that the tracker refuses before it writes anything: a blank name, a subject the type does not take or a missing one it does, a
    // terminal starting state, and a parent (of the type given, none for a root) that cannot contain the type. Null when there is none.
    [ReturnsResultCodes(21000, 29639, 41002)]
    [ReturnsResultCodeRange(20032, 20033)]
    private IGenericMessage? StartRefusal(ExecutionItemStart start, IExecutionItemType? parentType)
    {
        if (string.IsNullOrWhiteSpace(start.Name))
            return OperationsLog<ExecutionTrackingService>.ExecutionItemNameRequired(_logger);

        var kind = start.ItemType.SubjectKind;
        if (kind.TakesSubject && (start.SubjectId is not { } subject || subject == Guid.Empty))
            return OperationsLog<ExecutionTrackingService>.ExecutionSubjectNotStated(_logger, start.Name, start.ItemType.Name, kind.Name);

        if (!kind.TakesSubject && start.SubjectId is { } stated)
            return OperationsLog<ExecutionTrackingService>.ExecutionSubjectNotTaken(_logger, start.Name, start.ItemType.Name, stated);

        if (start.StartingState.IsTerminal)
            return OperationsLog<ExecutionTrackingService>.ExecutionStartingStateTerminal(_logger, start.Name, start.StartingState.Name);

        return parentType is not null && !parentType.CanContain(start.ItemType)
            ? OperationsLog<ExecutionTrackingService>.InvalidContainment(_logger, parentType.Name, start.ItemType.Name)
            : null;
    }

    // The state and times a started item is written with; a start time the caller stated is kept in place of the time of the write.
    private static void StartAt(ExecutionItem poco, ExecutionItemStart start)
    {
        ApplyTimingFields(poco, start.StartingState);
        if (poco.StartedAt is not null && start.StartedAt is { } startedAt)
            poco.StartedAt = startedAt;
    }

    // The tenant a child of a held parent takes: the parent's. Why the caller's tenants are not read again: the parent was held, so the caller may change it,
    // and its tenant with it. A different stated tenant is refused, and nothing is recorded under a parent recorded with the empty tenant (FDW-7989).
    [ReturnsResultCodes(21005, 21007, 91003)]
    private Result<Guid> HeldParentTenant(ExecutionItemStart start, Guid parentId, Guid parentTenant)
    {
        if (parentTenant == Guid.Empty)
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionParentHasNoTenant(_logger, start.Name, parentId));

        if (start.TenantId is not { } stated || stated == parentTenant)
            return Result<Guid>.Succeeded(parentTenant);

        return stated == Guid.Empty
            ? Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionTenantEmpty(_logger, start.Name))
            : Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionTenantDiffersFromParent(_logger, start.Name, stated, parentId, parentTenant));
    }

    // The first events of a started item: Created, in Scheduled as every item is created, and the move to its starting state when that is not Scheduled.
    private static List<ExecutionEvent> StartEvents(ExecutionItem poco, ExecutionItemStart start, int first)
    {
        var scheduled = ExecutionStateTypes.Scheduled.Name;
        List<ExecutionEvent> events = [ExecutionEventRecord.CreatePoco(poco.Id, first, CreatedEvent, null, scheduled, $"Execution item '{poco.Name}' created", null, start.Actor)];
        if (!string.Equals(start.StartingState.Name, scheduled, StringComparison.Ordinal))
        {
            events.Add(ExecutionEventRecord.CreatePoco(
                poco.Id, first + 1, StateChangeEvent, scheduled, start.StartingState.Name, $"Execution item '{poco.Name}' started {start.StartingState.Name}", null, start.Actor));
        }

        return events;
    }

    // A change of a held item's state with its StateChange event, in one transaction; the item answered is the one the change wrote.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HeldExecutionItem>> Move(
        HeldExecutionItem item, ExecutionItem poco, IExecutionStateType held, IReadOnlyList<string> sets, string? message, string? actor, CancellationToken cancellationToken)
    {
        var written = await WriteWithEvents(
            poco.Id,
            item.NextSequence,
            first => [ExecutionEventRecord.CreatePoco(poco.Id, first, StateChangeEvent, held.Name, poco.State, message, null, actor)],
            (unit, token) => ChangeState(unit, poco, held, sets, token),
            cancellationToken).ConfigureAwait(false);
        return written.HasSucceeded(out var writtenValue)
            ? Result<HeldExecutionItem>.Succeeded(new HeldExecutionItem(new ExecutionItemRecord(poco), item.TenantId, NextOf(item, writtenValue)))
            : written.PassUp<HeldExecutionItem>();
    }

    // Why the caller's time and not the time of the write (FDW-9639): a held item's end is written after it ended, often in the background.
    private static void EndAt(ExecutionItem item, DateTimeOffset completedAt)
    {
        item.CompletedAt = completedAt;
        if (item.StartedAt is { } startedAt)
            item.DurationMs = (long)(completedAt - startedAt).TotalMilliseconds;
    }

    // Why an item others also write keeps no next number: their events come between, so its next number is read with each batch.
    private static int? NextOf(HeldExecutionItem item, int next) => item.NextSequence is null ? null : next;

    // Writes a change of an item (an insert of the item, an update of its state, or none) and its events in one transaction, the events numbered
    // from the number known, or from one read when none is. When another writer took one of the numbers, the whole unit is written again after the newest
    // number, up to the declared attempts. Why the whole unit: the change was rolled back with its events, and a change that no longer applies is refused then.
    // Answers the number the item's next event takes.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> WriteWithEvents(
        Guid itemId,
        int? known,
        Func<int, IReadOnlyList<ExecutionEvent>> numbered,
        Func<IDataGatewayTransaction, CancellationToken, Task<Result>>? change,
        CancellationToken cancellationToken)
    {
        var next = known;
        for (var attempt = 1; attempt <= _eventAttempts; attempt++)
        {
            if (next is not { } first)
            {
                var read = await GetNextSequenceNumber(itemId, cancellationToken).ConfigureAwait(false);
                if (!read.HasSucceeded(out var readValue))
                    return read.PassUp<int>();

                first = readValue;
            }

            var events = numbered(first);
            var written = await WriteUnit(itemId, events, change, cancellationToken).ConfigureAwait(false);
            if (written.Result.IsSuccess)
                return Result<int>.Succeeded(first + events.Count);

            if (!written.EventsRefused)
                return written.Result.PassUp<int>();

            if (await NumberTaken(itemId, first, cancellationToken).ConfigureAwait(false) is not { } newest)
                return written.Result.Caused(OperationsLog<ExecutionTrackingService>.ExecutionRecordsNotWritten(_logger, itemId, "writing its events")).PassUp<int>();

            if (attempt < _eventAttempts)
                OperationsLog<ExecutionTrackingService>.ExecutionEventNumberTaken(_logger, itemId, first, newest, attempt, _eventAttempts);

            next = newest;
        }

        return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionEventNumbersSpent(_logger, itemId, _eventAttempts));
    }

    // One write of a unit, sent whole again after a wait while the store ends it as a deadlock victim, up to the declared attempts. Why that is safe: the store
    // rolled the whole unit back, so nothing of it exists and the same ids can be written.
    private async Task<UnitWrite> WriteUnit(
        Guid itemId, IReadOnlyList<ExecutionEvent> events, Func<IDataGatewayTransaction, CancellationToken, Task<Result>>? change, CancellationToken cancellationToken)
    {
        var written = await WriteOnce(itemId, events, change, cancellationToken).ConfigureAwait(false);
        for (var attempt = 1; written.IsVictim && attempt < _eventAttempts; attempt++)
        {
            OperationsLog<ExecutionTrackingService>.ExecutionRecordsWrittenAgain(_logger, itemId, attempt, _eventAttempts);
            await Task.Delay(RandomNumberGenerator.GetInt32(ShortestWaitMs, LongestWaitMs) * attempt, cancellationToken).ConfigureAwait(false);
            written = await WriteOnce(itemId, events, change, cancellationToken).ConfigureAwait(false);
        }

        return written;
    }

    // One transaction: the change, the events, the commit. Disposing the unit without the commit rolls it back. A refused event insert is
    // answered as it came, for the caller to judge whether its numbers were taken.
    private async Task<UnitWrite> WriteOnce(
        Guid itemId, IReadOnlyList<ExecutionEvent> events, Func<IDataGatewayTransaction, CancellationToken, Task<Result>>? change, CancellationToken cancellationToken)
    {
        var begun = await Gateway.BeginTransaction(_dataStoreName!, cancellationToken).ConfigureAwait(false);
        if (begun.IsCancelled)
            return new UnitWrite(begun.WithoutValue(), false);

        if (!begun.HasSucceeded(out var unit) || unit is null)
            return new UnitWrite(begun.PassUp().Caused(OperationsLog<ExecutionTrackingService>.ExecutionRecordsNotWritten(_logger, itemId, "opening the transaction")), false);

        await using (unit.ConfigureAwait(false))
        {
            if (change is not null && await change(unit, cancellationToken).ConfigureAwait(false) is { IsSuccess: false } refused)
                return new UnitWrite(refused, false, FailureCategory.IsDeadlockVictim(refused));

            var inserted = await InsertRows(unit, events, ContainerNameExecutionEvent, cancellationToken).ConfigureAwait(false);
            if (inserted.IsCancelled)
                return new UnitWrite(inserted, false);

            if (inserted.IsFailure)
                return new UnitWrite(inserted, true, FailureCategory.IsDeadlockVictim(inserted));

            var committed = await unit.Commit(cancellationToken).ConfigureAwait(false);
            if (committed.IsCancelled)
                return new UnitWrite(committed, false);

            return committed.IsSuccess
                ? new UnitWrite(committed, false)
                : new UnitWrite(committed.Caused(OperationsLog<ExecutionTrackingService>.ExecutionRecordsNotWritten(_logger, itemId, "committing")), false);
        }
    }

    // Whether another writer took a number of the batch: the item's next number, read again, is past the batch's first. Why the newest number and not the
    // store's error: it says so the same way for every store, and no error text is read. Null when no number was taken, or the read failed.
    private async Task<int?> NumberTaken(Guid itemId, int first, CancellationToken cancellationToken)
    {
        var read = await GetNextSequenceNumber(itemId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            // The caller answers the refused write itself. GetNextSequenceNumber has logged why the number was not read.
            read.LogAndEnd(reason => reason);
            return null;
        }

        return readValue > first ? readValue : null;
    }

    // The rows as plain inserts in the caller's transaction, a statement for each MostRowsPerInsert. Why never a bulk copy: it locks whole pages of the events, and
    // its foreign key check whole pages of the items, so two runs that write their records at the same time end each other as deadlock victims.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> InsertRows<T>(IDataGatewayTransaction unit, IReadOnlyList<T> rows, string container, CancellationToken cancellationToken)
    {
        foreach (var rowsOfOne in new InsertCommand<T>(rows) { StaysSerial = true }.InBatchesOf(MostRowsPerInsert))
        {
            var inserted = await unit.Execute<int>(rowsOfOne, TargetFor(container), cancellationToken).ConfigureAwait(false);
            if (!inserted.IsSuccess)
                return inserted.PassUp();
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> InsertItem(IDataGatewayTransaction unit, ExecutionItem poco, CancellationToken cancellationToken)
    {
        var inserted = await InsertRows<ExecutionItem>(unit, [poco], ContainerNameExecutionItem, cancellationToken).ConfigureAwait(false);
        if (inserted.IsCancelled)
            return inserted;

        return inserted.IsSuccess
            ? inserted
            : inserted.Caused(OperationsLog<ExecutionTrackingService>.ExecutionRecordsNotWritten(_logger, poco.Id, "writing the item"));
    }

    // The update of a held item's state, made only while the item is still in the state the caller holds. Zero rows changed is another writer's move,
    // refused and never written over.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ChangeState(
        IDataGatewayTransaction unit, ExecutionItem poco, IExecutionStateType held, IReadOnlyList<string> sets, CancellationToken cancellationToken)
    {
        var changed = await unit.Execute<int>(
            new UpdateCommand<ExecutionItem>(poco)
            {
                Sets = sets,
                Filter = new FilterExpression
                {
                    Root = new FilterGroup
                    {
                        Operator = LogicalOperator.And,
                        Nodes = [Condition(nameof(ExecutionItem.Id), "Equal", poco.Id), Condition(nameof(ExecutionItem.State), "Equal", held.Name)]
                    }
                }
            },
            TargetFor(ContainerNameExecutionItem),
            cancellationToken).ConfigureAwait(false);
        if (changed.IsCancelled)
            return changed.WithoutValue();

        if (!changed.HasSucceeded(out var changedValue))
            return changed.PassUp().Caused(OperationsLog<ExecutionTrackingService>.ExecutionRecordsNotWritten(_logger, poco.Id, "changing its state"));

        return changedValue > 0
            ? Result.Succeeded()
            : Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionStateMoved(_logger, poco.Id, held.Name, poco.State));
    }

    // What one transaction answered, whether it was the event insert that was refused, and whether the store ended it as a deadlock victim before its commit.
    // Why a refused commit is never a victim here: its answer may have been lost, and the unit may be written.
    private readonly record struct UnitWrite(Result Result, bool EventsRefused, bool IsVictim = false);
}
