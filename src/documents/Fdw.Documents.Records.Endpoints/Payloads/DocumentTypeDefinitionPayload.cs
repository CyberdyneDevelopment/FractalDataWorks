using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A document type on the wire.</summary>
public sealed record DocumentTypeDefinitionPayload : ScopedDefinitionPayload, IDocumentTypeDefinition
{
    /// <inheritdoc />
    public string Name { get; init; } = string.Empty;

    /// <inheritdoc />
    public string? Description { get; init; }

    /// <summary>Gets the attributes a document of the type carries, in the order they are shown.</summary>
    public IReadOnlyList<DocumentTypeAttributePayload> Attributes { get; init; } = [];

    IReadOnlyList<IDocumentTypeAttribute> IDocumentTypeDefinition.Attributes => Attributes;

    /// <inheritdoc />
    public string? Workflow { get; init; }

    /// <summary>Gets the person or role who keeps documents of the type.</summary>
    public DefinitionPrincipalPayload? Custodian { get; init; }

    IDefinitionPrincipal? IDocumentTypeDefinition.Custodian => Custodian;

    /// <summary>Gets the first thing wrong with the kind the body names for the custodian, or null.</summary>
    /// <returns>The problem, or null.</returns>
    public string? KindProblem() =>
        Custodian is { } custodian && !custodian.KindIsKnown() ? $"the custodian has no known kind '{custodian.Kind}'" : null;

    /// <inheritdoc />
    public string? Classification { get; init; }

    /// <inheritdoc />
    public int? HideAfterRecordedDays { get; init; }

    /// <inheritdoc />
    public int? PurgeAfterHiddenDays { get; init; }

    /// <summary>Gets the values copied from a record into a new document of the type.</summary>
    public IReadOnlyList<DocumentTypeCopyRulePayload> CopyRules { get; init; } = [];

    IReadOnlyList<IDocumentTypeCopyRule> IDocumentTypeDefinition.CopyRules => CopyRules;

    /// <inheritdoc />
    public string? SettingsJson { get; init; }

    /// <summary>Copies a definition.</summary>
    /// <param name="d">The definition.</param>
    /// <returns>The copy.</returns>
    public static DocumentTypeDefinitionPayload From(IDocumentTypeDefinition d) => new()
    {
        Id = d.Id, Code = d.Code, TenantId = d.TenantId, OrganizationId = d.OrganizationId, Locked = d.Locked,
        Name = d.Name, Description = d.Description, Attributes = DocumentTypeAttributePayload.From(d.Attributes), Workflow = d.Workflow,
        Custodian = DefinitionPrincipalPayload.From(d.Custodian), Classification = d.Classification,
        HideAfterRecordedDays = d.HideAfterRecordedDays, PurgeAfterHiddenDays = d.PurgeAfterHiddenDays,
        CopyRules = DocumentTypeCopyRulePayload.From(d.CopyRules), SettingsJson = d.SettingsJson,
    };
}
