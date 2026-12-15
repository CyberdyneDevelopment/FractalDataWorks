using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Kinds of record.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.RecordKind)]
public sealed class RecordKindDefinitionKind : DocumentDefinitionKind<IRecordKindDefinition, RecordKindDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="RecordKindDefinitionKind"/> class.</summary>
    public RecordKindDefinitionKind()
        : base(DefinitionKinds.RecordKind)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IRecordKindDefinition> Of(IDocumentRecordStore store) => store.RecordKinds;

    /// <inheritdoc />
    protected override RecordKindDefinitionPayload Copy(IRecordKindDefinition definition) => RecordKindDefinitionPayload.From(definition);
}
