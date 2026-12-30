namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A rule that a kind of record node is expected to have a document of a type (FDW-3398); it is what <see cref="IRecordRequirement"/> entries come from.</summary>
public interface IRequirementRuleDefinition : IScopedDefinition
{
    /// <summary>Gets the code of the record kind the rule applies to.</summary>
    string RecordKind { get; }

    /// <summary>Gets the code of the document type expected.</summary>
    string ExpectedDocumentType { get; }

    /// <summary>Gets the name shown for the rule.</summary>
    string Name { get; }

    /// <summary>Gets who a requirement from the rule is assigned to, or null when no one is.</summary>
    IDefinitionPrincipal? Assignee { get; }

    /// <summary>Gets how many days after it opens a requirement from the rule is due, or null when it has no due date.</summary>
    int? DueDays { get; }

    /// <summary>Gets the code of the rule whose requirement must be met before this one opens, or null when it opens at once.</summary>
    string? OpensAfter { get; }
}
