using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Requirement rules on a record kind.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.RequirementRule)]
public sealed class RequirementRuleDefinitionKind : DocumentDefinitionKind<IRequirementRuleDefinition, RequirementRuleDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="RequirementRuleDefinitionKind"/> class.</summary>
    public RequirementRuleDefinitionKind()
        : base(DefinitionKinds.RequirementRule)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IRequirementRuleDefinition> Of(IDocumentRecordStore store) => store.RequirementRules;

    /// <inheritdoc />
    protected override RequirementRuleDefinitionPayload Copy(IRequirementRuleDefinition definition) => RequirementRuleDefinitionPayload.From(definition);

    /// <inheritdoc />
    protected override string? Problem(RequirementRuleDefinitionPayload payload) => payload.KindProblem();
}
