using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A RequirementOutcome definition on the wire.</summary>
public sealed record RequirementOutcomeDefinitionPayload : ScopedDefinitionPayload, IRequirementOutcomeDefinition
{
    /// <inheritdoc />
    public string Name { get; init; } = string.Empty;

    /// <summary>Copies a definition.</summary>
    /// <param name="d">The definition.</param>
    /// <returns>The copy.</returns>
    public static RequirementOutcomeDefinitionPayload From(IRequirementOutcomeDefinition d) => new()
    {
        Id = d.Id, Code = d.Code, TenantId = d.TenantId, OrganizationId = d.OrganizationId, Locked = d.Locked, Name = d.Name,
    };
}
