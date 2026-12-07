using System.Collections.Generic;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A document type an organization keeps documents of (FDW-3398); it also names the retention policy that applies to them.</summary>
/// <remarks>A null member means the type has none of that setting.</remarks>
public interface IDocumentTypeDefinition : IScopedDefinition
{
    /// <summary>Gets the name shown for the type.</summary>
    string Name { get; }

    /// <summary>Gets what the type is for, or null when nothing is said.</summary>
    string? Description { get; }

    /// <summary>Gets the attributes a document of the type carries, in the order they are shown, each with whether the type requires it and whether documents of the type can be searched by it.</summary>
    IReadOnlyList<IDocumentTypeAttribute> Attributes { get; }

    /// <summary>Gets the code of the workflow (<see cref="IWorkflowDefinition"/>) a document of the type follows, or null when it follows none.</summary>
    string? Workflow { get; }

    /// <summary>Gets who keeps documents of the type (a person or a role), or null when no one is named.</summary>
    IDefinitionPrincipal? Custodian { get; }

    /// <summary>Gets the code of the classification documents of the type are kept under, or null when none is set.</summary>
    string? Classification { get; }

    /// <summary>Gets the days after the Recorded mark a document is hidden, or null when it is never hidden.</summary>
    int? HideAfterRecordedDays { get; }

    /// <summary>Gets the days after a document is hidden that it is purged, or null when it is never purged.</summary>
    int? PurgeAfterHiddenDays { get; }

    /// <summary>Gets the values copied from a record into a new document of the type.</summary>
    IReadOnlyList<IDocumentTypeCopyRule> CopyRules { get; }

    /// <summary>Gets the application's own settings for the type (its schedule, for one) as a JSON object FDW does not read, or null when there are none.</summary>
    string? SettingsJson { get; }
}
