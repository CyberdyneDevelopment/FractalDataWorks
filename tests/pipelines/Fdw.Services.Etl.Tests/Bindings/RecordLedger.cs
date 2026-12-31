using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Moq;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The execution records of BufferedRunRecords.feature (FDW-9639): a tracker double that keeps, in the order they were written, each move of state, event and
/// Complete, and answers a read of an item with the state its last write left it in. What else the run's end does (a broadcast, a signal, a report's read) is
/// written to the same ledger, so the order across them can be read.
/// </summary>
internal sealed class RecordLedger
{
    private readonly List<string> _written = [];
    private readonly Dictionary<Guid, string> _states = [];
    private readonly List<IExecutionEvent> _events = [];

    /// <summary>Initializes a new instance of the <see cref="RecordLedger"/> class.</summary>
    public RecordLedger()
    {
        Tracker.Setup(t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, IExecutionStateType, string?, string?, CancellationToken>((item, state, _, _, _) => Write(item, state.Name, state.Name))
            .ReturnsAsync(Result.Succeeded());
        Tracker.Setup(t => t.RecordEvent(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, string, string?, IReadOnlyDictionary<string, object?>?, string?, CancellationToken>((item, type, _, data, _, _) => Event(item, type, data))
            .ReturnsAsync(Result<IExecutionEvent>.Succeeded(Mock.Of<IExecutionEvent>()));
        Tracker.Setup(t => t.Complete(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, bool, string?, string?, CancellationToken>((item, success, _, _, _) => Write(item, "Complete", success ? "Succeeded" : "Failed"))
            .ReturnsAsync(Result.Succeeded());
        Tracker.Setup(t => t.Close(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, IExecutionStateType, string?, string?, CancellationToken>((item, end, _, _, _) => Write(item, "Complete", end.IsSuccess ? "Succeeded" : end.Name))
            .ReturnsAsync(Result.Succeeded());
        Tracker.Setup(t => t.GetItem(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid item, CancellationToken _) => Result<IExecutionItem>.Succeeded(Item(StateOf(item))));
        Tracker.Setup(t => t.GetEvents(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid item, CancellationToken _) => Result<IReadOnlyList<IExecutionEvent>>.Succeeded(EventsOf(item)));
    }

    /// <summary>Gets the tracker double.</summary>
    public Mock<IExecutionTracker> Tracker { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the names an item is written under in <see cref="Written"/>: an orchestration's root and child, by their ids.</summary>
    public Dictionary<Guid, string> Names { get; } = [];

    /// <summary>Gets what was written, in order: each write named by its item (when it has a name) and what it wrote.</summary>
    public IReadOnlyList<string> Written
    {
        get
        {
            lock (_written)
            {
                return [.. _written];
            }
        }
    }

    /// <summary>Splits a list written in a step.</summary>
    /// <param name="values">The list, comma separated.</param>
    /// <returns>Its entries.</returns>
    public static string[] List(string values) => values.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToArray();

    /// <summary>Writes a note in the order of the records.</summary>
    /// <param name="what">What happened.</param>
    public void Note(string what)
    {
        lock (_written)
        {
            _written.Add(what);
        }
    }

    /// <summary>Gets the state an item is in after the writes so far; an item never written to is Queued.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The state's name.</returns>
    public string StateOf(Guid item)
    {
        lock (_written)
        {
            return _states.TryGetValue(item, out var state) ? state : "Queued";
        }
    }

    private static IExecutionItem Item(string state)
    {
        var type = new Mock<IExecutionStateType>();
        type.SetupGet(s => s.Name).Returns(state);
        type.SetupGet(s => s.IsTerminal).Returns(state is "Succeeded" or "Failed");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.State).Returns(type.Object);
        return item.Object;
    }

    private List<IExecutionEvent> EventsOf(Guid item)
    {
        lock (_written)
        {
            return _events.FindAll(recorded => recorded.ExecutionItemId == item);
        }
    }

    private void Event(Guid item, string type, IReadOnlyDictionary<string, object?>? data)
    {
        var recorded = new Mock<IExecutionEvent>();
        recorded.SetupGet(e => e.ExecutionItemId).Returns(item);
        recorded.SetupGet(e => e.EventType).Returns(type);
        recorded.SetupGet(e => e.Data).Returns(data);
        lock (_written)
        {
            _events.Add(recorded.Object);
        }

        Note(type);
    }

    private void Write(Guid item, string what, string state)
    {
        lock (_written)
        {
            _written.Add(Names.TryGetValue(item, out var name) ? name + ":" + what : what);
            _states[item] = state;
        }
    }
}
