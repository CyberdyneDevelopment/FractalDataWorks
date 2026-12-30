using System;
using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// What a write of several held items (<see cref="IExecutionTracker.Write"/>) writes for one item, in this order: its start, when the write starts it; its
/// events; its end, when the write ends it.
/// </summary>
/// <remarks>
/// An item the write starts is under a held parent, under the item an earlier write of the same batch starts, or under none (a root). An item the write
/// starts and ends is written once, already ended, with every event the two writes of it would have written.
/// </remarks>
public sealed record ExecutionItemWrite
{
    private ExecutionItemWrite(Guid id, ExecutionItemStart? start, HeldExecutionItem? parent, Guid? parentInBatch, HeldExecutionItem? item)
    {
        Id = id;
        Start = start;
        Parent = parent;
        ParentInBatch = parentInBatch;
        Item = item;
    }

    /// <summary>Gets the start of the item, when the write starts it.</summary>
    public ExecutionItemStart? Start { get; }

    /// <summary>Gets the held parent of the item the write starts, or none.</summary>
    public HeldExecutionItem? Parent { get; }

    /// <summary>Gets the Id of the item an earlier write of the same batch starts, which is the parent of the item this write starts, or none.</summary>
    public Guid? ParentInBatch { get; }

    /// <summary>Gets the held item the write changes, when it does not start it.</summary>
    public HeldExecutionItem? Item { get; }

    /// <summary>Gets the events of the item, in the order they are numbered, after its first events when the write starts it.</summary>
    public IReadOnlyList<ExecutionEventEntry> Events { get; init; } = [];

    /// <summary>Gets how the write ends the item, or none.</summary>
    public ExecutionItemEnd? End { get; init; }

    /// <summary>Gets the Id of the item the write is for.</summary>
    public Guid Id { get; }

    /// <summary>A write that starts an item under a held parent, or a root when the parent is none.</summary>
    /// <param name="start">What the caller states of the item.</param>
    /// <param name="parent">The held parent, or none for a root.</param>
    /// <returns>The write.</returns>
    public static ExecutionItemWrite Starting(ExecutionItemStart start, HeldExecutionItem? parent) => new(start.Id, start, parent, null, null);

    /// <summary>A write that starts an item under the item an earlier write of the same batch starts.</summary>
    /// <param name="start">What the caller states of the item.</param>
    /// <param name="parent">The Id of the parent's start, earlier in the batch.</param>
    /// <returns>The write.</returns>
    public static ExecutionItemWrite StartingUnder(ExecutionItemStart start, Guid parent) => new(start.Id, start, null, parent, null);

    /// <summary>A write that changes a held item: records events on it, ends it, or both.</summary>
    /// <param name="item">The held item.</param>
    /// <returns>The write.</returns>
    public static ExecutionItemWrite Changing(HeldExecutionItem item) => new(item.Item.Id, null, null, null, item);
}
