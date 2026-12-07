using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A reminder rule on the wire.</summary>
public sealed record ReminderRuleDefinitionPayload : ScopedDefinitionPayload, IReminderRuleDefinition
{
    /// <inheritdoc />
    public string Name { get; init; } = string.Empty;

    /// <inheritdoc />
    public string WorkflowCode { get; init; } = string.Empty;

    /// <summary>Gets the point the rule starts counting at.</summary>
    public WorkflowPointPayload StartsAt { get; init; } = new();

    IWorkflowPoint IReminderRuleDefinition.StartsAt => StartsAt;

    /// <summary>Gets the point that ends the rule.</summary>
    public WorkflowPointPayload EndsAt { get; init; } = new();

    IWorkflowPoint IReminderRuleDefinition.EndsAt => EndsAt;

    /// <inheritdoc />
    public string EndsWhen { get; init; } = string.Empty;

    /// <inheritdoc />
    public int DaysAllowed { get; init; }

    /// <inheritdoc />
    public int? RepeatEveryDays { get; init; }

    /// <inheritdoc />
    public string Channel { get; init; } = string.Empty;

    /// <summary>Gets who the reminder goes to.</summary>
    public IReadOnlyList<DefinitionPrincipalPayload> Recipients { get; init; } = [];

    IReadOnlyList<IDefinitionPrincipal> IReminderRuleDefinition.Recipients => Recipients;

    /// <inheritdoc />
    public int? EscalateAfterDays { get; init; }

    /// <summary>Gets who the escalation goes to.</summary>
    public IReadOnlyList<DefinitionPrincipalPayload> EscalationRecipients { get; init; } = [];

    IReadOnlyList<IDefinitionPrincipal> IReminderRuleDefinition.EscalationRecipients => EscalationRecipients;

    /// <summary>Gets the first thing wrong with the kinds the body names, or null when each is one the collections hold.</summary>
    /// <returns>The problem, or null.</returns>
    public string? KindProblem() =>
        !StartsAt.KindIsKnown() ? $"the point the rule starts at has no known kind '{StartsAt.Kind}'"
        : !EndsAt.KindIsKnown() ? $"the point the rule ends at has no known kind '{EndsAt.Kind}'"
        : Recipients.Concat(EscalationRecipients).FirstOrDefault(principal => !principal.KindIsKnown()) is { } unknown ? $"a person, role or address has no known kind '{unknown.Kind}'"
        : null;

    /// <summary>Copies a definition.</summary>
    /// <param name="d">The definition.</param>
    /// <returns>The copy.</returns>
    public static ReminderRuleDefinitionPayload From(IReminderRuleDefinition d) => new()
    {
        Id = d.Id, Code = d.Code, TenantId = d.TenantId, OrganizationId = d.OrganizationId, Locked = d.Locked,
        Name = d.Name, WorkflowCode = d.WorkflowCode, StartsAt = WorkflowPointPayload.From(d.StartsAt), EndsAt = WorkflowPointPayload.From(d.EndsAt),
        EndsWhen = d.EndsWhen, DaysAllowed = d.DaysAllowed, RepeatEveryDays = d.RepeatEveryDays, Channel = d.Channel,
        Recipients = DefinitionPrincipalPayload.From(d.Recipients),
        EscalateAfterDays = d.EscalateAfterDays, EscalationRecipients = DefinitionPrincipalPayload.From(d.EscalationRecipients),
    };
}
