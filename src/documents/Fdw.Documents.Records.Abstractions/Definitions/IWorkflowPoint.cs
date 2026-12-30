namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A point in a workflow a reminder rule starts or ends at (FDW-9034): a mark or a stage.</summary>
public interface IWorkflowPoint
{
    /// <summary>Gets the kind of point, one of <see cref="WorkflowPointKinds"/>.</summary>
    IWorkflowPointKind Kind { get; }

    /// <summary>Gets the code of the mark or of the stage.</summary>
    string Code { get; }
}
