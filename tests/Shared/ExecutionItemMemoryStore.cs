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

namespace Fdw.Tests.Shared;

/// <summary>
/// The operational store of the execution tracker held in memory (FDW-7989): it keeps the items and events the tracker writes and answers a read of items
/// with the rows its filter matches, by Id, tenant, parent, root, correlation, type, state, subject and times, in the order and page it asks for, so a test runs
/// the real <c>ExecutionTrackingService</c> and sees what it reaches. Each operator decides its own match, as every other in-memory reader does (FDW-9505).
/// Every other write through the same gateway (a run row) succeeds and is kept as a command. A write in a transaction is kept as it is made, and the commit
/// succeeds. A connection that is switched off refuses every read, write and transaction begun from then on, as the gateway refuses a connection it does not
/// admit; a transaction begun before keeps its connection.
/// </summary>
internal sealed class ExecutionItemMemoryStore
{
    private static readonly IComparer<object?> ValueOrder = new NullsFirst();

    private (Task Release, TaskCompletionSource Waiting)? _paused;

    private static readonly Dictionary<string, Func<ExecutionItem, object?>> Columns = new Dictionary<string, Func<ExecutionItem, object?>>(StringComparer.Ordinal)
    {
        ["Id"] = item => item.Id,
        ["TenantId"] = item => item.TenantId,
        ["ParentExecutionItemId"] = item => item.ParentExecutionItemId,
        ["RootExecutionItemId"] = item => item.RootExecutionItemId,
        ["CorrelationId"] = item => item.CorrelationId,
        ["ItemType"] = item => item.ItemType,
        ["State"] = item => item.State,
        ["SubjectId"] = item => item.SubjectId,
        ["DueAt"] = item => item.DueAt,
        ["CreatedAt"] = item => item.CreatedAt,
        ["CompletedAt"] = item => item.CompletedAt,
    };

    /// <summary>Initializes a new instance of the <see cref="ExecutionItemMemoryStore"/> class.</summary>
    public ExecutionItemMemoryStore()
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => (ReadFailure ?? SwitchedOff) is { } failure
                ? GenericResult<IEnumerable<ExecutionItem>>.Failure(failure)
                : GenericResult<IEnumerable<ExecutionItem>>.Success(ItemsMatching(command)));
        gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => (ReadFailure ?? SwitchedOff) is { } failure
                ? GenericResult<IEnumerable<ExecutionEvent>>.Failure(failure)
                : GenericResult<IEnumerable<ExecutionEvent>>.Success([.. Events.OrderByDescending(e => e.SequenceNumber)]));
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget _, CancellationToken _) => BareWrite(command));
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, CancellationToken _) => BareWrite(command));
        gateway
            .Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Begin);
        Gateways = new Provider(gateway.Object);
    }

    /// <summary>Gets or sets the refusal every read, bare write and transaction begun answers while the connection is switched off; null while it is on.</summary>
    public IGenericMessage? SwitchedOff { get; set; }

    /// <summary>Gets the items the store holds; a test adds the items that were recorded before it starts.</summary>
    public List<ExecutionItem> Items { get; } = [];

    /// <summary>Gets the events the store holds.</summary>
    public List<ExecutionEvent> Events { get; } = [];

    /// <summary>Gets the writes that were neither an item nor an event (a run row).</summary>
    public List<IDataCommand> OtherWrites { get; } = [];

    /// <summary>Gets the items' states as they were last written, by item id, so a test sees whether a change was written.</summary>
    public Dictionary<Guid, string> WrittenStates { get; } = [];

    /// <summary>Gets or sets the failure every read answers; null when the reads succeed.</summary>
    public IGenericMessage? ReadFailure { get; set; }

    /// <summary>Gets the gateway provider the tracker is given.</summary>
    public IDataGatewayProvider Gateways { get; }

    /// <summary>Adds an item recorded before the test, in the given tenant and state, under the given parent.</summary>
    /// <param name="name">The item's name.</param>
    /// <param name="tenantId">Its tenant; <see cref="Guid.Empty"/> for an item recorded with the empty tenant.</param>
    /// <param name="state">Its state.</param>
    /// <param name="parent">Its parent, or null for a root.</param>
    /// <param name="pipelineName">The pipeline the item runs, recorded as its parameter, or null.</param>
    /// <returns>The item.</returns>
    public ExecutionItem Add(string name, Guid tenantId, string state = "Running", ExecutionItem? parent = null, string? pipelineName = null)
    {
        var id = Guid.NewGuid();
        var item = new ExecutionItem
        {
            Id = id,
            ParentExecutionItemId = parent?.Id,
            RootExecutionItemId = parent is null ? id : parent.RootExecutionItemId,
            ItemType = "Job",
            Name = name,
            State = state,
            CorrelationId = parent?.Id.ToString("N"),
            Parameters = pipelineName is null ? null : $"{{\"PipelineName\":\"{pipelineName}\"}}",
            TenantId = tenantId,
        };
        Items.Add(item);
        return item;
    }

    /// <summary>Has the next bare write or transaction begun wait until <paramref name="release"/> completes.</summary>
    /// <param name="release">What the write waits for.</param>
    /// <returns>A task that completes when the write is waiting.</returns>
    public Task PauseNextWrite(Task release)
    {
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _paused = (release, waiting);
        return waiting.Task;
    }

    private async Task Paused()
    {
        if (_paused is not { } paused)
            return;

        _paused = null;

        paused.Waiting.TrySetResult();
        await paused.Release.ConfigureAwait(false);
    }

    private async Task<IGenericResult<int>> BareWrite(IDataCommand command)
    {
        await Paused().ConfigureAwait(false);
        return SwitchedOff is { } off ? GenericResult<int>.Failure(off) : Write(command);
    }

    private async Task<IGenericResult<IDataGatewayTransaction>> Begin()
    {
        await Paused().ConfigureAwait(false);
        return SwitchedOff is { } off
            ? GenericResult<IDataGatewayTransaction>.Failure(off)
            : GenericResult<IDataGatewayTransaction>.Success(Unit());
    }

    private IDataGatewayTransaction Unit()
    {
        var unit = new Mock<IDataGatewayTransaction>();
        unit
            .Setup(u => u.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Write(command));
        unit.Setup(u => u.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        unit.Setup(u => u.DisposeAsync()).Returns(ValueTask.CompletedTask);
        return unit.Object;
    }

    private IGenericResult<int> Write(IDataCommand command)
    {
        switch (command)
        {
            case InsertCommand<ExecutionItem> insert:
                Items.AddRange(insert.Data);
                break;
            case InsertCommand<ExecutionEvent> events:
                Events.AddRange(events.Data);
                break;
            case UpdateCommand<ExecutionItem> update:
                WrittenStates[update.Data.Id] = update.Data.State;
                break;
            default:
                OtherWrites.Add(command);
                break;
        }

        return GenericResult<int>.Success(1);
    }

    private List<ExecutionItem> ItemsMatching(IDataCommand command)
    {
        if (command is not QueryCommand<ExecutionItem> query)
            return [.. Items];

        IEnumerable<ExecutionItem> kept = query.Filter?.Root is { } root ? Items.Where(item => FilterNodeKinds.Matches(root, condition => Satisfies(item, condition))) : Items;
        foreach (var field in query.Ordering?.OrderedFields.Reverse() ?? [])
        {
            var column = Columns[field.PropertyName];
            kept = ReferenceEquals(field.Direction, SortDirections.Descending)
                ? kept.OrderByDescending(column, ValueOrder)
                : kept.OrderBy(column, ValueOrder);
        }

        if (query.Paging is { } page)
            kept = page.Take is { } most ? kept.Skip(page.Skip).Take(most) : kept.Skip(page.Skip);

        return [.. kept];
    }

    // As InMemoryQuery judges a row: a missing value matches no operator that needs one.
    private static bool Satisfies(ExecutionItem item, IFilterCondition condition)
    {
        if (condition.Operator is not FilterOperatorBase op)
            throw new NotSupportedException($"The memory store does not read the operator {condition.Operator.Name}.");

        var value = Columns[condition.PropertyName](item);
        return (value is not null || !op.RequiresValue) && op.Matches(value, condition.Value);
    }

    // A missing value sorts first ascending and last descending, as SQL Server sorts a null.
    private sealed class NullsFirst : IComparer<object?>
    {
        public int Compare(object? x, object? y)
            => x is null ? (y is null ? 0 : -1) : y is null ? 1 : FilterValueComparer.Compare(x, y);
    }

    private sealed class Provider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }
}
