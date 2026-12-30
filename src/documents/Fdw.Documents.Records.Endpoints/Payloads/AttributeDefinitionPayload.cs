using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>An attribute on the wire.</summary>
public sealed record AttributeDefinitionPayload : ScopedDefinitionPayload, IAttributeDefinition
{
    /// <inheritdoc />
    public string Name { get; init; } = string.Empty;

    /// <inheritdoc />
    public string DataType { get; init; } = string.Empty;

    /// <inheritdoc />
    public string AppliesTo { get; init; } = string.Empty;

    /// <inheritdoc />
    public bool Required { get; init; }

    /// <inheritdoc />
    public bool Searchable { get; init; }

    /// <summary>Gets the values the attribute may take, when it lists them.</summary>
    public IReadOnlyList<AttributeChoicePayload> Choices { get; init; } = [];

    IReadOnlyList<IAttributeChoice> IAttributeDefinition.Choices => Choices;

    /// <inheritdoc />
    public string? ChoicesFrom { get; init; }

    /// <summary>Copies a definition.</summary>
    /// <param name="d">The definition.</param>
    /// <returns>The copy.</returns>
    public static AttributeDefinitionPayload From(IAttributeDefinition d) => new()
    {
        Id = d.Id, Code = d.Code, TenantId = d.TenantId, OrganizationId = d.OrganizationId, Locked = d.Locked,
        Name = d.Name, DataType = d.DataType, AppliesTo = d.AppliesTo, Required = d.Required, Searchable = d.Searchable,
        Choices = d.Choices.Select(choice => new AttributeChoicePayload { Code = choice.Code, Label = choice.Label }).ToList(),
        ChoicesFrom = d.ChoicesFrom,
    };
}
