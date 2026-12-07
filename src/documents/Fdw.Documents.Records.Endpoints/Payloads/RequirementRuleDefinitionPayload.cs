using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A requirement rule on the wire.</summary>
public sealed record RequirementRuleDefinitionPayload : ScopedDefinitionPayload, IRequirementRuleDefinition
{
    /// <inheritdoc />
    public string Name { get; init; } = string.Empty;

    /// <inheritdoc />
    public string RecordKind { get; init; } = string.Empty;

    /// <inheritdoc />
    public string ExpectedDocumentType { get; init; } = string.Empty;

    /// <summary>Gets the person or role the requirement is assigned to.</summary>
    public DefinitionPrincipalPayload? Assignee { get; init; }

    IDefinitionPrincipal? IRequirementRuleDefinition.Assignee => Assignee;

    /// <summary>Gets the first thing wrong with the kind the body names for the assignee, or null.</summary>
    /// <returns>The problem, or null.</returns>
    public string? KindProblem() =>
        Assignee is { } assignee && !assignee.KindIsKnown() ? $"the assignee has no known kind '{assignee.Kind}'" : null;

    /// <inheritdoc />
    public int? DueDays { get; init; }

    /// <inheritdoc />
    public string? OpensAfter { get; init; }

    /// <summary>Copies a definition.</summary>
    /// <param name="d">The definition.</param>
    /// <returns>The copy.</returns>
    public static RequirementRuleDefinitionPayload From(IRequirementRuleDefinition d) => new()
    {
        Id = d.Id, Code = d.Code, TenantId = d.TenantId, OrganizationId = d.OrganizationId, Locked = d.Locked,
        Name = d.Name, RecordKind = d.RecordKind, ExpectedDocumentType = d.ExpectedDocumentType,
        Assignee = DefinitionPrincipalPayload.From(d.Assignee), DueDays = d.DueDays, OpensAfter = d.OpensAfter,
    };
}
