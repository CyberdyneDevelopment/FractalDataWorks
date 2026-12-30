using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Reminder rules on a workflow.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.ReminderRule)]
public sealed class ReminderRuleDefinitionKind : DocumentDefinitionKind<IReminderRuleDefinition, ReminderRuleDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="ReminderRuleDefinitionKind"/> class.</summary>
    public ReminderRuleDefinitionKind()
        : base(DefinitionKinds.ReminderRule)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IReminderRuleDefinition> Of(IDocumentRecordStore store) => store.ReminderRules;

    /// <inheritdoc />
    protected override ReminderRuleDefinitionPayload Copy(IReminderRuleDefinition definition) => ReminderRuleDefinitionPayload.From(definition);

    /// <inheritdoc />
    protected override string? Problem(ReminderRuleDefinitionPayload payload) => payload.KindProblem();
}
