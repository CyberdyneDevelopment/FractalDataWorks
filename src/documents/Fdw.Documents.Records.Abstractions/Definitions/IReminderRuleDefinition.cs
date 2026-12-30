using System.Collections.Generic;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>
/// A reminder rule of a workflow (FDW-9034): "a document that has not moved from this point to that one within so many days", how often to
/// repeat, where to send it and whom to escalate to. An <see cref="IReminderEntry"/> records each send it makes.
/// </summary>
public interface IReminderRuleDefinition : IScopedDefinition
{
    /// <summary>Gets the name shown for the rule.</summary>
    string Name { get; }

    /// <summary>Gets the code of the workflow the rule belongs to (<see cref="IWorkflowDefinition"/>).</summary>
    string WorkflowCode { get; }

    /// <summary>Gets the point, a mark or a stage, the rule starts counting at.</summary>
    IWorkflowPoint StartsAt { get; }

    /// <summary>Gets the point, a mark or a stage, that ends the rule.</summary>
    IWorkflowPoint EndsAt { get; }

    /// <summary>Gets which document reaching <see cref="EndsAt"/> ends the clock, a code the application defines (for example the document itself, or the one that replaces it).</summary>
    string EndsWhen { get; }

    /// <summary>Gets the days allowed between the two points.</summary>
    int DaysAllowed { get; }

    /// <summary>Gets the days between repeats, or null when the reminder is sent once.</summary>
    int? RepeatEveryDays { get; }

    /// <summary>Gets the channel the reminder goes out on, a code the application defines.</summary>
    string Channel { get; }

    /// <summary>Gets who is reminded: people, roles and addresses.</summary>
    IReadOnlyList<IDefinitionPrincipal> Recipients { get; }

    /// <summary>Gets the days after which the reminder escalates, or null when it never does.</summary>
    int? EscalateAfterDays { get; }

    /// <summary>Gets who is told on escalation; empty when the rule does not escalate.</summary>
    IReadOnlyList<IDefinitionPrincipal> EscalationRecipients { get; }
}
