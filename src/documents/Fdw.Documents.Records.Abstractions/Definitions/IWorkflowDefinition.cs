namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>
/// A named workflow (FDW-9034): the stages documents pass through and the reminders that watch them. Stages (<see cref="IWorkflowStageDefinition"/>)
/// and reminder rules (<see cref="IReminderRuleDefinition"/>) point at it by code; document types point at it by
/// <see cref="IDocumentTypeDefinition.Workflow"/>.
/// </summary>
public interface IWorkflowDefinition : IScopedDefinition
{
    /// <summary>Gets the name shown for the workflow.</summary>
    string Name { get; }

    /// <summary>Gets what the workflow is for, or null when no description is given.</summary>
    string? Description { get; }
}
