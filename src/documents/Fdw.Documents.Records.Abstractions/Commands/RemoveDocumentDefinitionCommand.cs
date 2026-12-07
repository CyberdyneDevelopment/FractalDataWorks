using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>Removes a document definition of a kind that a tenant or an organization holds; it answers true once removed.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "RemoveDocumentDefinition", RestrictToCurrentCompilation = true)]
public sealed class RemoveDocumentDefinitionCommand : DocumentRecordCommandBase<bool>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public RemoveDocumentDefinitionCommand()
        : base("RemoveDocumentDefinition")
    {
        Kind = string.Empty;
        TenantId = Guid.Empty;
        DefinitionId = Guid.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="RemoveDocumentDefinitionCommand"/> class.</summary>
    /// <param name="kind">The kind of definition, one of <see cref="Definitions.DefinitionKinds"/>.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="organizationId">The organization that holds it, or null for one the tenant holds.</param>
    /// <param name="definitionId">The definition's public id.</param>
    public RemoveDocumentDefinitionCommand(string kind, Guid tenantId, Guid? organizationId, Guid definitionId)
        : base("RemoveDocumentDefinition")
    {
        Kind = kind;
        TenantId = tenantId;
        OrganizationId = organizationId;
        DefinitionId = definitionId;
    }

    /// <summary>Gets the kind of definition, one of <see cref="Definitions.DefinitionKinds"/>.</summary>
    public string Kind { get; }

    /// <summary>Gets the tenant.</summary>
    public Guid TenantId { get; }

    /// <summary>Gets the organization that holds it, or null for one the tenant holds.</summary>
    public Guid? OrganizationId { get; }

    /// <summary>Gets the definition's public id.</summary>
    public Guid DefinitionId { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(string.IsNullOrWhiteSpace(Kind) ? "the kind of definition is not named" : null, TenantProblem(TenantId), IdProblem(DefinitionId, Kind));
}
