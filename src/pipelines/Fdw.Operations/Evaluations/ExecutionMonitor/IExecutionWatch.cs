using System;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.TypeCollections.Execution;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>An option of <see cref="ExecutionWatches"/> (FDW-9502): what an ExecutionMonitor reads for one subject type.</summary>
public interface IExecutionWatch : ITypeOption<int, IExecutionWatch>
{
    /// <summary>Gets the type of the execution items the subject's executor reports, whose subject is the watched configuration.</summary>
    IExecutionItemType ItemType { get; }

    /// <summary>Gets a value indicating whether a run time is judged: whether the items run long enough to overrun.</summary>
    bool JudgesRunTime { get; }

    /// <summary>When the subject's next execution is due, as the subject reports it; none when its executions are not due at set times.</summary>
    /// <param name="subject">The subject judged.</param>
    /// <returns>The due time; none when there is none.</returns>
    DateTimeOffset? DueAt(IEvaluationSubject subject);

    /// <summary>When an execution item began to wait to start: when it was due, or when it was queued for an executor whose items are not due at set times.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The moment; none for an item that does not state it, which is not judged late.</returns>
    DateTimeOffset? WaitedFrom(IExecutionItem item);
}
