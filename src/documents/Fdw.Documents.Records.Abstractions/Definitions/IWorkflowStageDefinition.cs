namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A workflow stage a document of a type passes through (FDW-3398); its <see cref="IStateChange"/> entries name it.</summary>
public interface IWorkflowStageDefinition : IScopedDefinition
{
    /// <summary>Gets the name shown for the stage.</summary>
    string Name { get; }

    /// <summary>Gets the code of the document type the stage belongs to.</summary>
    string DocumentType { get; }

    /// <summary>Gets the stage's place among its document type's stages, first is lowest.</summary>
    int Order { get; }

    /// <summary>Gets the code of the workflow the stage belongs to, or null for a stage of the document type alone.</summary>
    string? Workflow { get; }

    /// <summary>Gets how many days a document may stay in the stage, or null when there is no limit.</summary>
    int? DaysAllowed { get; }

    /// <summary>Gets who approves a document leaving the stage, or null when no approval is needed.</summary>
    IDefinitionPrincipal? ApprovedBy { get; }

    /// <summary>Gets what reaching the stage marks about a document, a code the application defines (for example Executed or Recorded), or null when reaching it marks nothing.</summary>
    string? Marks { get; }
}
