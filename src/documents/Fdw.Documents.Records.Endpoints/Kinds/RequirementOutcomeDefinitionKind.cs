using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>The requirement history outcomes an organization offers: the values of <see cref="IRequirementEvent.Outcome"/>.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.RequirementOutcome)]
public sealed class RequirementOutcomeDefinitionKind : DocumentDefinitionKind<IRequirementOutcomeDefinition, RequirementOutcomeDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="RequirementOutcomeDefinitionKind"/> class.</summary>
    public RequirementOutcomeDefinitionKind()
        : base(DefinitionKinds.RequirementOutcome)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IRequirementOutcomeDefinition> Of(IDocumentRecordStore store) => store.RequirementOutcomes;

    /// <inheritdoc />
    protected override RequirementOutcomeDefinitionPayload Copy(IRequirementOutcomeDefinition definition) => RequirementOutcomeDefinitionPayload.From(definition);

    /// <inheritdoc />
    protected override string? Problem(RequirementOutcomeDefinitionPayload payload) =>
        string.IsNullOrWhiteSpace(payload.Name) ? "the RequirementOutcome has no name" : null;
}
