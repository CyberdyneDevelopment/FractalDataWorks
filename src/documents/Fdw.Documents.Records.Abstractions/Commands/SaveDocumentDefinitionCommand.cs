using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>Saves a document definition of a kind, new or changed, at the level its tenant and organization ids name; it answers true once saved.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "SaveDocumentDefinition", RestrictToCurrentCompilation = true)]
public sealed class SaveDocumentDefinitionCommand : DocumentRecordCommandBase<bool>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public SaveDocumentDefinitionCommand()
        : base("SaveDocumentDefinition")
    {
        Kind = string.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="SaveDocumentDefinitionCommand"/> class.</summary>
    /// <param name="kind">The kind of definition, one of <see cref="Definitions.DefinitionKinds"/>.</param>
    /// <param name="definition">The definition, of the interface its kind names.</param>
    public SaveDocumentDefinitionCommand(string kind, Definitions.IScopedDefinition? definition)
        : base("SaveDocumentDefinition")
    {
        Kind = kind;
        Definition = definition;
    }

    /// <summary>Gets the kind of definition, one of <see cref="Definitions.DefinitionKinds"/>.</summary>
    public string Kind { get; }

    /// <summary>Gets the definition.</summary>
    public Definitions.IScopedDefinition? Definition { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(
            string.IsNullOrWhiteSpace(Kind) ? "the kind of definition is not named" : null,
            EntityProblem(Definition, entity => entity.Id, Kind),
            Definition is not null && string.IsNullOrWhiteSpace(Definition.Code) ? $"the {Kind} has no code" : null,
            Definition is not null && Definition.OrganizationId is not null && Definition.TenantId is null ? $"the {Kind} names an organization but no tenant" : null);
}
