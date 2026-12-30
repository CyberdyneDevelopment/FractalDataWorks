using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Workflows a document type follows.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.Workflow)]
public sealed class WorkflowDefinitionKind : DocumentDefinitionKind<IWorkflowDefinition, WorkflowDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="WorkflowDefinitionKind"/> class.</summary>
    public WorkflowDefinitionKind()
        : base(DefinitionKinds.Workflow)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IWorkflowDefinition> Of(IDocumentRecordStore store) => store.Workflows;

    /// <inheritdoc />
    protected override WorkflowDefinitionPayload Copy(IWorkflowDefinition definition) => WorkflowDefinitionPayload.From(definition);
}
