using System;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.TypeCollections.Execution;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>Base class for the options of <see cref="ExecutionWatches"/> (FDW-9502), using the CRTP pattern.</summary>
public abstract class ExecutionWatchBase : TypeOptionBase<ExecutionWatchBase>, IExecutionWatch
{
    private readonly string _itemType;

    /// <summary>Initializes a new instance of the <see cref="ExecutionWatchBase"/> class.</summary>
    /// <param name="name">The name of the subject type watched.</param>
    /// <param name="description">What is watched, as the console shows it.</param>
    /// <param name="itemType">The name of the execution item type its executor reports.</param>
    /// <param name="judgesRunTime">Whether a run time is judged.</param>
    protected ExecutionWatchBase(string name, string description, string itemType, bool judgesRunTime)
        : base(name, name, description, "ExecutionWatches")
    {
        _itemType = itemType;
        JudgesRunTime = judgesRunTime;
    }

    /// <inheritdoc/>
    /// <remarks>Found by name when it is read, so the two collections need no order of loading.</remarks>
    public IExecutionItemType ItemType => ExecutionItemTypes.ByName(_itemType);

    /// <inheritdoc/>
    public bool JudgesRunTime { get; }

    /// <inheritdoc/>
    public abstract DateTimeOffset? DueAt(IEvaluationSubject subject);

    /// <inheritdoc/>
    public abstract DateTimeOffset? WaitedFrom(IExecutionItem item);
}
