using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// The subjects an ExecutionMonitor watches (FDW-9502), one option for each, by the name of its subject type: which executions it reads and what it reports of them. The
/// evaluator finds the option of the subject it judges by name; it never tests the subject's type.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(ExecutionWatchBase), typeof(IExecutionWatch), typeof(ExecutionWatches))]
public abstract partial class ExecutionWatches : TypeCollectionBase<ExecutionWatchBase, IExecutionWatch>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
