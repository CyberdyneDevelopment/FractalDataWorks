using Fdw.Collections;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A kind of point in a workflow a rule names (FDW-9034).</summary>
public interface IWorkflowPointKind : ITypeOption<int, WorkflowPointKindBase>
{
}
