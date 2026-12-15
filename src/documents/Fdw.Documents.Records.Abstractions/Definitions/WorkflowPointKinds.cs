using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>The kinds of point in a workflow a reminder rule starts or ends at (FDW-9034): a mark or a stage.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WorkflowPointKindBase), typeof(IWorkflowPointKind), typeof(WorkflowPointKinds))]
public abstract partial class WorkflowPointKinds : TypeCollectionBase<WorkflowPointKindBase, IWorkflowPointKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
