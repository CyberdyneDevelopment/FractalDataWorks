using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// The kinds of configuration an execution item executes (FDW-9505): Pipeline, Schedule, and None for an item that executes no configuration of its own.
/// </summary>
[TypeCollection(typeof(ExecutionSubjectKindBase), typeof(IExecutionSubjectKind), typeof(ExecutionSubjectKinds))]
[ExcludeFromCodeCoverage]
public abstract partial class ExecutionSubjectKinds : TypeCollectionBase<ExecutionSubjectKindBase, IExecutionSubjectKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
