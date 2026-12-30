using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>The requirement statuses an organization offers: the values of <see cref="IRecordRequirement.Status"/>.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.RequirementStatus)]
public sealed class RequirementStatusDefinitionKind : DocumentDefinitionKind<IRequirementStatusDefinition, RequirementStatusDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="RequirementStatusDefinitionKind"/> class.</summary>
    public RequirementStatusDefinitionKind()
        : base(DefinitionKinds.RequirementStatus)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IRequirementStatusDefinition> Of(IDocumentRecordStore store) => store.RequirementStatuses;

    /// <inheritdoc />
    protected override RequirementStatusDefinitionPayload Copy(IRequirementStatusDefinition definition) => RequirementStatusDefinitionPayload.From(definition);

    /// <inheritdoc />
    protected override string? Problem(RequirementStatusDefinitionPayload payload) =>
        string.IsNullOrWhiteSpace(payload.Name) ? "the RequirementStatus has no name" : null;
}
