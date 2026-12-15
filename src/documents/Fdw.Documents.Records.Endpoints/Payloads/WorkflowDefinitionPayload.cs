using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A workflow on the wire.</summary>
public sealed record WorkflowDefinitionPayload : ScopedDefinitionPayload, IWorkflowDefinition
{
    /// <inheritdoc />
    public string Name { get; init; } = string.Empty;

    /// <inheritdoc />
    public string? Description { get; init; }

    /// <summary>Copies a definition.</summary>
    /// <param name="d">The definition.</param>
    /// <returns>The copy.</returns>
    public static WorkflowDefinitionPayload From(IWorkflowDefinition d) => new()
    {
        Id = d.Id, Code = d.Code, TenantId = d.TenantId, OrganizationId = d.OrganizationId, Locked = d.Locked,
        Name = d.Name, Description = d.Description,
    };
}
