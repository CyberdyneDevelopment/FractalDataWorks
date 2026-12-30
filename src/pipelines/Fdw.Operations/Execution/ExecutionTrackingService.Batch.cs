using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations.Execution;

/// <summary>
/// The write of several held items in one transaction: what their creates, event batches and closes write one at a time, in one insert of the new items,
/// one update for each item the batch ends that it did not start, and one insert of every event.
/// </summary>
public sealed partial class ExecutionTrackingService
{
    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<HeldExecutionItem>>> Write(IReadOnlyList<ExecutionItemWrite> writes, CancellationToken cancellationToken = default)
        => WriteBatch(writes, null, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HeldExecutionItem>> Write(
        ExecutionItemWrite write, Func<IDataGatewayTransaction, CancellationToken, Task<Result>> ownRows, CancellationToken cancellationToken = default)
    {
        var written = await WriteBatch([write], ownRows, cancellationToken).ConfigureAwait(false);
        return written.HasSucceeded(out var items) && items is [var held]
            ? Result<HeldExecutionItem>.Succeeded(held)
            : written.PassUp<HeldExecutionItem>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<HeldExecutionItem>>> Write(
        IReadOnlyList<ExecutionItemWrite> writes, Func<IDataGatewayTransaction, CancellationToken, Task<Result>> ownRows, CancellationToken cancellationToken = default)
        => WriteBatch(writes, ownRows, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<HeldExecutionItem>>> WriteBatch(
        IReadOnlyList<ExecutionItemWrite> writes, Func<IDataGatewayTransaction, CancellationToken, Task<Result>>? ownRows, CancellationToken cancellationToken)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        if (writes.Count == 0)
            return Result<IReadOnlyList<HeldExecutionItem>>.Succeeded([]);

        var planned = new List<PlannedWrite>(writes.Count);
        var started = new Dictionary<Guid, PlannedWrite>();
        foreach (var write in writes)
        {
            var plan = await Plan(write, started, cancellationToken).ConfigureAwait(false);
            if (!plan.HasSucceeded(out var planValue))
                return plan.PassUp<IReadOnlyList<HeldExecutionItem>>();

            planned.Add(planValue!);
            if (write.Start is not null)
                started[write.Id] = planValue!;
        }

        var numbered = await Number(planned, cancellationToken).ConfigureAwait(false);
        if (!numbered.IsSuccess)
            return numbered.PassUp<IReadOnlyList<HeldExecutionItem>>();

        var first = writes[0].Id;
        var unit = await WriteOnce(first, [.. planned.SelectMany(plan => plan.Events)], (transaction, token) => ChangeWithOwnRows(transaction, planned, ownRows, token), cancellationToken)
            .ConfigureAwait(false);
        if (!unit.Result.IsSuccess)
        {
            return unit.EventsRefused
                ? unit.Result.Caused(OperationsLog<ExecutionTrackingService>.ExecutionRecordsNotWritten(_logger, first, "writing its events")).PassUp<IReadOnlyList<HeldExecutionItem>>()
                : unit.Result.PassUp<IReadOnlyList<HeldExecutionItem>>();
        }

        await Announce(planned, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<HeldExecutionItem>>.Succeeded([.. planned.Select(plan => plan.Written())]);
    }

    // What one write of the batch writes, refused as its own write would be: the start's checks, an end that its own close would refuse.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PlannedWrite>> Plan(ExecutionItemWrite write, Dictionary<Guid, PlannedWrite> started, CancellationToken cancellationToken)
    {
        var planned = write.Start is { } start
            ? await PlanStart(write, start, started, cancellationToken).ConfigureAwait(false)
            : Result<PlannedWrite>.Succeeded(new PlannedWrite(write, ExecutionItemRecord.PocoOf(write.Item!.Item, write.Item.TenantId), write.Item.TenantId, write.Item.Item.State, false));
        if (!planned.HasSucceeded(out var plannedValue) || write.End is not { } end)
            return planned;

        var plan = plannedValue!;
        if (!end.FinalState.IsTerminal)
            return Failure.From(OperationsLog<ExecutionTrackingService>.StateIsNotTerminal(_logger, write.Id, end.FinalState.Name));

        if (end.CompletedAt == default)
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionEndTimeNotStated(_logger, write.Id, end.FinalState.Name));

        var valid = ValidateStateTransition(write.Id, ExecutionStateTypes.ByName(plan.Poco.State), end.FinalState);
        if (!valid.IsSuccess)
            return valid.PassUp<PlannedWrite>();

        plan.Before = ExecutionStateTypes.ByName(plan.Poco.State);
        plan.Poco.State = end.FinalState.Name;
        plan.Poco.ResultCode = end.ResultCode;
        plan.Poco.ResultMessage = end.ResultMessage;
        EndAt(plan.Poco, end.CompletedAt);
        return planned;
    }

    // A start under a held parent, under a start earlier in the batch, or a root: the same checks and tenant as a held create.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PlannedWrite>> PlanStart(ExecutionItemWrite write, ExecutionItemStart start, Dictionary<Guid, PlannedWrite> started, CancellationToken cancellationToken)
    {
        var parent = ParentOf(write, start, started);
        if (!parent.HasSucceeded(out var under))
            return parent.PassUp<PlannedWrite>();

        if (StartRefusal(start, under?.Type) is { } refused)
            return Failure.From(refused);

        var tenant = under is { } held
            ? HeldParentTenant(start, held.Id, held.TenantId)
            : await ResolveTenant(start.Name, start.TenantId, null, null, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<PlannedWrite>();

        // A root, or the child of an item that hands its work on (FDW-9505), is the root of its own tree.
        var root = under is { } container && !container.Type.HandsWorkOn ? container.RootId : start.Id;
        var poco = ExecutionItemRecord.StartPoco(start, under?.Id, root, tenantValue);
        StartAt(poco, start);
        return Result<PlannedWrite>.Succeeded(new PlannedWrite(write, poco, tenantValue, start.StartingState, true));
    }

    // The parent a start is under: a held one, or the start of an earlier write of the batch; none for a root. A parent named in the batch that the batch
    // does not start before it is not found.
    [ReturnsResultCodes(31001)]
    private Result<StartParent?> ParentOf(ExecutionItemWrite write, ExecutionItemStart start, Dictionary<Guid, PlannedWrite> started)
    {
        if (write.ParentInBatch is { } named)
        {
            return started.TryGetValue(named, out var planned)
                ? Result<StartParent?>.Succeeded(new StartParent(named, planned.Write.Start!.ItemType, planned.TenantId, planned.Poco.RootExecutionItemId))
                : Failure.From(OperationsLog<ExecutionTrackingService>.ParentExecutionItemNotFound(_logger, named, start.Name));
        }

        return write.Parent is { } held
            ? Result<StartParent?>.Succeeded(new StartParent(held.Item.Id, held.Item.ItemType, held.TenantId, held.Item.RootId))
            : Result<StartParent?>.NoValue();
    }

    // The numbers of each write's events: from 1 for an item the batch starts, from the held next number, or from one read when the held item does not know it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Number(List<PlannedWrite> planned, CancellationToken cancellationToken)
    {
        foreach (var plan in planned)
        {
            if ((plan.Inserted ? FirstSequenceNumber : plan.Write.Item!.NextSequence) is { } known)
            {
                plan.Number(known);
                continue;
            }

            var read = await GetNextSequenceNumber(plan.Write.Id, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue))
                return read.PassUp();

            plan.Number(readValue);
        }

        return Result.Succeeded();
    }

    // The caller's rows first, so a second call for the same key waits on its row and not on the item.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ChangeWithOwnRows(
        IDataGatewayTransaction unit, List<PlannedWrite> planned, Func<IDataGatewayTransaction, CancellationToken, Task<Result>>? ownRows, CancellationToken cancellationToken)
        => ownRows is not null && await ownRows(unit, cancellationToken).ConfigureAwait(false) is { IsSuccess: false } refused
            ? refused
            : await ChangeAll(unit, planned, cancellationToken).ConfigureAwait(false);

    // The new items in one insert, in the batch's order (a parent before its children), then the update of each item the batch ends that it did not start.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ChangeAll(IDataGatewayTransaction unit, List<PlannedWrite> planned, CancellationToken cancellationToken)
    {
        List<ExecutionItem> inserted = [.. planned.Where(plan => plan.Inserted).Select(plan => plan.Poco)];
        if (inserted.Count > 0)
        {
            var items = await unit.Execute<int>(new InsertCommand<ExecutionItem>(inserted), TargetFor(ContainerNameExecutionItem), cancellationToken).ConfigureAwait(false);
            if (items.IsCancelled)
                return items.WithoutValue();

            if (!items.IsSuccess)
                return items.PassUp().Caused(OperationsLog<ExecutionTrackingService>.ExecutionRecordsNotWritten(_logger, inserted[0].Id, "writing the items"));
        }

        foreach (var plan in planned.Where(plan => !plan.Inserted && plan.Write.End is not null))
        {
            var changed = await ChangeState(unit, plan.Poco, plan.Before!, CloseSets, cancellationToken).ConfigureAwait(false);
            if (!changed.IsSuccess)
                return changed;
        }

        return Result.Succeeded();
    }

    // What the writes of the batch log one at a time, and the notification rules told of each end.
    private async Task Announce(List<PlannedWrite> planned, CancellationToken cancellationToken)
    {
        foreach (var plan in planned)
        {
            if (plan.Write.Start is { } start)
                OperationsLog<ExecutionTrackingService>.ExecutionItemCreated(_logger, plan.Poco.Id, start.Name, start.ItemType.Name);

            if (plan.Write.Events.Count > 0)
                OperationsLog<ExecutionTrackingService>.ExecutionEventsRecorded(_logger, plan.Poco.Id, plan.Write.Events.Count, plan.EventsFrom);

            if (plan.Write.End is not { } end)
                continue;

            if (end.FinalState.IsSuccess)
                OperationsLog<ExecutionTrackingService>.ExecutionItemCompletedSuccess(_logger, plan.Poco.Id);
            else
                OperationsLog<ExecutionTrackingService>.ExecutionItemCompletedFailure(_logger, plan.Poco.Id, end.ResultCode);

            await EmitTerminalNotifications(plan.Poco, end.FinalState, end.FinalState.IsSuccess, cancellationToken).ConfigureAwait(false);
        }
    }

    // The parent of a start: its Id, its type, its tenant and the root of its tree.
    private sealed record StartParent(Guid Id, IExecutionItemType Type, Guid TenantId, Guid RootId);

    // One write of the batch as it will be written: the item as it is stored after it, its tenant, the state an update of it is made from, and its events.
    private sealed class PlannedWrite(ExecutionItemWrite write, ExecutionItem poco, Guid tenantId, IExecutionStateType before, bool inserted)
    {
        public ExecutionItemWrite Write { get; } = write;

        public ExecutionItem Poco { get; } = poco;

        public Guid TenantId { get; } = tenantId;

        public IExecutionStateType? Before { get; set; } = before;

        public bool Inserted { get; } = inserted;

        public List<ExecutionEvent> Events { get; } = [];

        public int EventsFrom { get; private set; }

        private int Next { get; set; }

        // The events in the order a create, a batch of events and a close would number them one after another.
        public void Number(int first)
        {
            var id = Poco.Id;
            if (Write.Start is { } start)
                Events.AddRange(StartEvents(Poco, start, first));

            EventsFrom = first + Events.Count;
            Events.AddRange(Write.Events.Select((entry, index) => ExecutionEventRecord.CreatePoco(id, EventsFrom + index, entry.EventType, null, null, entry.Message, entry.Data, entry.Actor)));
            if (Write.End is { } end)
                Events.Add(ExecutionEventRecord.CreatePoco(id, first + Events.Count, StateChangeEvent, Before!.Name, Poco.State, end.ResultMessage, null, null));

            Next = first + Events.Count;
        }

        // The held item as the batch wrote it: a started item knows its next number, a changed one keeps knowing it only when it did before.
        public HeldExecutionItem Written()
            => new(new ExecutionItemRecord(Poco), TenantId, Inserted || Write.Item!.NextSequence is not null ? Next : null);
    }
}
