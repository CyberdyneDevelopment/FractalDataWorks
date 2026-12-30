using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A workflow stage on the wire.</summary>
public sealed record WorkflowStageDefinitionPayload : ScopedDefinitionPayload, IWorkflowStageDefinition
{
    /// <inheritdoc />
    public string Name { get; init; } = string.Empty;

    /// <inheritdoc />
    public string DocumentType { get; init; } = string.Empty;

    /// <inheritdoc />
    public int Order { get; init; }

    /// <inheritdoc />
    public string? Workflow { get; init; }

    /// <inheritdoc />
    public int? DaysAllowed { get; init; }

    /// <summary>Gets the person or role who approves the stage.</summary>
    public DefinitionPrincipalPayload? ApprovedBy { get; init; }

    IDefinitionPrincipal? IWorkflowStageDefinition.ApprovedBy => ApprovedBy;

    /// <summary>Gets the first thing wrong with the kind the body names for the approver, or null.</summary>
    /// <returns>The problem, or null.</returns>
    public string? KindProblem() =>
        ApprovedBy is { } approver && !approver.KindIsKnown() ? $"the approver has no known kind '{approver.Kind}'" : null;

    /// <inheritdoc />
    public string? Marks { get; init; }

    /// <summary>Copies a definition.</summary>
    /// <param name="d">The definition.</param>
    /// <returns>The copy.</returns>
    public static WorkflowStageDefinitionPayload From(IWorkflowStageDefinition d) => new()
    {
        Id = d.Id, Code = d.Code, TenantId = d.TenantId, OrganizationId = d.OrganizationId, Locked = d.Locked,
        Name = d.Name, DocumentType = d.DocumentType, Order = d.Order, Workflow = d.Workflow, DaysAllowed = d.DaysAllowed,
        ApprovedBy = DefinitionPrincipalPayload.From(d.ApprovedBy), Marks = d.Marks,
    };
}
