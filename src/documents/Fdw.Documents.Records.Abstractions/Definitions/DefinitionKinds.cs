namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>The kinds of document definition, as a DocumentRecord connection saves and removes them by kind.</summary>
public static class DefinitionKinds
{
    /// <summary>A document type (<see cref="IDocumentTypeDefinition"/>).</summary>
    public const string DocumentType = "DocumentType";

    /// <summary>An attribute (<see cref="IAttributeDefinition"/>).</summary>
    public const string Attribute = "Attribute";

    /// <summary>A record kind (<see cref="IRecordKindDefinition"/>).</summary>
    public const string RecordKind = "RecordKind";

    /// <summary>A workflow (<see cref="IWorkflowDefinition"/>).</summary>
    public const string Workflow = "Workflow";

    /// <summary>A workflow stage (<see cref="IWorkflowStageDefinition"/>).</summary>
    public const string WorkflowStage = "WorkflowStage";

    /// <summary>A reminder rule (<see cref="IReminderRuleDefinition"/>).</summary>
    public const string ReminderRule = "ReminderRule";

    /// <summary>A requirement rule (<see cref="IRequirementRuleDefinition"/>).</summary>
    public const string RequirementRule = "RequirementRule";

    /// <summary>A link kind (<see cref="ILinkKindDefinition"/>).</summary>
    public const string LinkKind = "LinkKind";

    /// <summary>A requirement status (<see cref="IRequirementStatusDefinition"/>).</summary>
    public const string RequirementStatus = "RequirementStatus";

    /// <summary>A requirement history outcome (<see cref="IRequirementOutcomeDefinition"/>).</summary>
    public const string RequirementOutcome = "RequirementOutcome";
}
