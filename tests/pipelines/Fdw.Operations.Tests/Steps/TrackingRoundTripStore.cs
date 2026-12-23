using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Moq;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The tracker's operational store held in memory for ExecutionTrackingRoundTrips.feature (FDW-9639), applying the rules the real one applies: an item is
/// read by its Id, an item's newest event number is read by its item, a write in a transaction is kept only when the transaction commits, an update
/// changes only the rows its filter matches and answers how many, and an event insert that repeats an (item, number) pair the store holds is refused as
/// a whole, as the unique index refuses it. It counts every call the tracker makes of the gateway: reads, transactions begun, writes and commits.
/// </summary>
internal sealed class TrackingRoundTripStore
{
    private static readonly Dictionary<string, Action<ExecutionItem, ExecutionItem>> Setters = new(StringComparer.Ordinal)
    {
        [nameof(ExecutionItem.State)] = (stored, written) => stored.State = written.State,
        [nameof(ExecutionItem.StartedAt)] = (stored, written) => stored.StartedAt = written.StartedAt,
        [nameof(ExecutionItem.CompletedAt)] = (stored, written) => stored.CompletedAt = written.CompletedAt,
        [nameof(ExecutionItem.DurationMs)] = (stored, written) => stored.DurationMs = written.DurationMs,
        [nameof(ExecutionItem.ResultCode)] = (stored, written) => stored.ResultCode = written.ResultCode,
        [nameof(ExecutionItem.ResultMessage)] = (stored, written) => stored.ResultMessage = written.ResultMessage,
    };

    /// <summary>Initializes a new instance of the <see cref="TrackingRoundTripStore"/> class.</summary>
    public TrackingRoundTripStore()
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => ReadItems(command));
        gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => ReadNewestEvent(command));
        gateway
            .Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, CancellationToken _) => Begin());
        Gateway = gateway.Object;
    }

    /// <summary>Gets the gateway the tracker is given.</summary>
    public IDataGateway Gateway { get; }

    /// <summary>Gets the items the store holds, by Id.</summary>
    public Dictionary<Guid, ExecutionItem> Items { get; } = [];

    /// <summary>Gets the events the store holds, in the order they were kept.</summary>
    public List<ExecutionEvent> Events { get; } = [];

    /// <summary>Gets the event inserts the store kept, each as the events it held.</summary>
    public List<IReadOnlyList<ExecutionEvent>> EventInserts { get; } = [];

    /// <summary>Gets how many reads the tracker made.</summary>
    public int Reads { get; private set; }

    /// <summary>Gets how many transactions the tracker began.</summary>
    public int Begun { get; private set; }

    /// <summary>Gets how many writes the tracker made inside its transactions.</summary>
    public int Writes { get; private set; }

    /// <summary>Gets how many transactions the tracker committed.</summary>
    public int Commits { get; private set; }

    /// <summary>Gets or sets how many event inserts still to come another writer gets ahead of: before each, it writes an event at the first number the insert takes.</summary>
    public int RivalInserts { get; set; }

    /// <summary>Gets or sets what another writer does to the store right after the tracker's next read of an item, between that read and the tracker's write.</summary>
    public Action? AfterNextItemRead { get; set; }

    /// <summary>Forgets the calls counted so far.</summary>
    public void Recount() => (Reads, Begun, Writes, Commits) = (0, 0, 0, 0);

    private IGenericResult<IEnumerable<ExecutionItem>> ReadItems(IDataCommand command)
    {
        Reads++;
        var id = (Guid)Equal(((QueryCommand<ExecutionItem>)command).Filter, nameof(ExecutionItem.Id))!;
        IEnumerable<ExecutionItem> read = Items.TryGetValue(id, out var item) ? [Copy(item)] : [];
        var rival = AfterNextItemRead;
        AfterNextItemRead = null;
        rival?.Invoke();
        return GenericResult<IEnumerable<ExecutionItem>>.Success(read);
    }

    private IGenericResult<IEnumerable<ExecutionEvent>> ReadNewestEvent(IDataCommand command)
    {
        Reads++;
        var query = (QueryCommand<ExecutionEvent>)command;
        var item = (Guid)Equal(query.Filter, nameof(ExecutionEvent.ExecutionItemId))!;
        Assert.Equal(1, query.Paging?.Take);
        return GenericResult<IEnumerable<ExecutionEvent>>.Success([.. Events.Where(e => e.ExecutionItemId == item).OrderByDescending(e => e.SequenceNumber).Take(1)]);
    }

    private IGenericResult<IDataGatewayTransaction> Begin()
    {
        Begun++;
        var pending = new List<Action>();
        var unit = new Mock<IDataGatewayTransaction>(MockBehavior.Strict);
        unit
            .Setup(u => u.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Write(command, pending));
        unit
            .Setup(u => u.Commit(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                Commits++;
                pending.ForEach(apply => apply());
                pending.Clear();
                return GenericResult.Success();
            });
        unit.Setup(u => u.DisposeAsync()).Returns(() =>
        {
            pending.Clear();
            return ValueTask.CompletedTask;
        });
        return GenericResult<IDataGatewayTransaction>.Success(unit.Object);
    }

    private IGenericResult<int> Write(IDataCommand command, List<Action> pending)
    {
        Writes++;
        return command switch
        {
            InsertCommand<ExecutionItem> insert => Keep(pending, insert.Data.Count(), () => insert.Data.ToList().ForEach(item => Items[item.Id] = Copy(item))),
            InsertCommand<ExecutionEvent> insert => InsertEvents([.. insert.Data], pending),
            UpdateCommand<ExecutionItem> update => Update(update, pending),
            _ => throw new NotSupportedException($"The round-trip store does not take {command.GetType().Name}."),
        };
    }

    private IGenericResult<int> InsertEvents(List<ExecutionEvent> events, List<Action> pending)
    {
        if (RivalInserts > 0)
        {
            RivalInserts--;
            Events.Add(new ExecutionEvent { ExecutionItemId = events[0].ExecutionItemId, SequenceNumber = events[0].SequenceNumber, EventType = "Rival" });
        }

        if (events.Exists(e => Events.Exists(held => held.ExecutionItemId == e.ExecutionItemId && held.SequenceNumber == e.SequenceNumber)))
            return GenericResult<int>.Failure(new GenericMessage("Cannot insert duplicate key row in object 'ops.ExecutionEvent' with unique index 'IX_ops_ExecutionEvent_ExecutionItemId'."));

        return Keep(pending, events.Count, () =>
        {
            Events.AddRange(events);
            EventInserts.Add(events);
        });
    }

    private IGenericResult<int> Update(UpdateCommand<ExecutionItem> update, List<Action> pending)
    {
        var id = (Guid)Equal(update.Filter, nameof(ExecutionItem.Id))!;
        var state = (string)Equal(update.Filter, nameof(ExecutionItem.State))!;
        if (!Items.TryGetValue(id, out var stored) || !string.Equals(stored.State, state, StringComparison.Ordinal))
            return GenericResult<int>.Success(0);

        var sets = update.Sets ?? throw new NotSupportedException("The round-trip store takes an update that names its fields.");
        return Keep(pending, 1, () =>
        {
            foreach (var field in sets)
                Setters[field](stored, update.Data);
        });
    }

    private static IGenericResult<int> Keep(List<Action> pending, int rows, Action apply)
    {
        pending.Add(apply);
        return GenericResult<int>.Success(rows);
    }

    // The value of the one Equal condition on a property, among the conditions of a filter and its groups.
    private static object? Equal(IFilterExpression? filter, string property)
    {
        var condition = Assert.Single(Conditions((filter as FilterExpression)?.Root), c => string.Equals(c.PropertyName, property, StringComparison.Ordinal));
        Assert.Equal("Equal", condition.Operator.Name);
        return condition.Value;
    }

    private static IEnumerable<FilterCondition> Conditions(IFilterNode? node)
        => node is FilterGroup group ? group.Nodes.SelectMany(Conditions) : node is FilterCondition condition ? [condition] : [];

    private static ExecutionItem Copy(ExecutionItem item) => new()
    {
        Id = item.Id,
        ParentExecutionItemId = item.ParentExecutionItemId,
        RootExecutionItemId = item.RootExecutionItemId,
        ItemType = item.ItemType,
        Name = item.Name,
        State = item.State,
        CorrelationId = item.CorrelationId,
        TriggerSource = item.TriggerSource,
        Parameters = item.Parameters,
        CreatedAt = item.CreatedAt,
        StartedAt = item.StartedAt,
        CompletedAt = item.CompletedAt,
        DurationMs = item.DurationMs,
        ResultCode = item.ResultCode,
        ResultMessage = item.ResultMessage,
        TenantId = item.TenantId,
        SubjectId = item.SubjectId,
        DueAt = item.DueAt,
    };
}
