using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Attributes a document or record carries.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.Attribute)]
public sealed class AttributeDefinitionKind : DocumentDefinitionKind<IAttributeDefinition, AttributeDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="AttributeDefinitionKind"/> class.</summary>
    public AttributeDefinitionKind()
        : base(DefinitionKinds.Attribute)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IAttributeDefinition> Of(IDocumentRecordStore store) => store.AttributeDefinitions;

    /// <inheritdoc />
    protected override AttributeDefinitionPayload Copy(IAttributeDefinition definition) => AttributeDefinitionPayload.From(definition);
}
