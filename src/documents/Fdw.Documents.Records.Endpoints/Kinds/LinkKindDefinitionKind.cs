using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Kinds of link between documents and what they point at.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.LinkKind)]
public sealed class LinkKindDefinitionKind : DocumentDefinitionKind<ILinkKindDefinition, LinkKindDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="LinkKindDefinitionKind"/> class.</summary>
    public LinkKindDefinitionKind()
        : base(DefinitionKinds.LinkKind)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<ILinkKindDefinition> Of(IDocumentRecordStore store) => store.LinkKinds;

    /// <inheritdoc />
    protected override LinkKindDefinitionPayload Copy(ILinkKindDefinition definition) => LinkKindDefinitionPayload.From(definition);
}
