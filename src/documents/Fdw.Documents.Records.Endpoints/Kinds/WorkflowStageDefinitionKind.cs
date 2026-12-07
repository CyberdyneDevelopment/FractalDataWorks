using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Stages of a workflow.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.WorkflowStage)]
public sealed class WorkflowStageDefinitionKind : DocumentDefinitionKind<IWorkflowStageDefinition, WorkflowStageDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="WorkflowStageDefinitionKind"/> class.</summary>
    public WorkflowStageDefinitionKind()
        : base(DefinitionKinds.WorkflowStage)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IWorkflowStageDefinition> Of(IDocumentRecordStore store) => store.WorkflowStages;

    /// <inheritdoc />
    protected override WorkflowStageDefinitionPayload Copy(IWorkflowStageDefinition definition) => WorkflowStageDefinitionPayload.From(definition);

    /// <inheritdoc />
    protected override string? Problem(WorkflowStageDefinitionPayload payload) => payload.KindProblem();
}
