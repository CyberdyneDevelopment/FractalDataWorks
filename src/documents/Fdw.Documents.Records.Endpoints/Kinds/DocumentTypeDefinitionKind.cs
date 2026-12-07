using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Document types.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentDefinitionKinds), DefinitionKinds.DocumentType)]
public sealed class DocumentTypeDefinitionKind : DocumentDefinitionKind<IDocumentTypeDefinition, DocumentTypeDefinitionPayload>
{
    /// <summary>Initializes a new instance of the <see cref="DocumentTypeDefinitionKind"/> class.</summary>
    public DocumentTypeDefinitionKind()
        : base(DefinitionKinds.DocumentType)
    {
    }

    /// <inheritdoc />
    protected override IDocumentDefinitions<IDocumentTypeDefinition> Of(IDocumentRecordStore store) => store.DocumentTypes;

    /// <inheritdoc />
    protected override DocumentTypeDefinitionPayload Copy(IDocumentTypeDefinition definition) => DocumentTypeDefinitionPayload.From(definition);

    /// <inheritdoc />
    protected override string? Problem(DocumentTypeDefinitionPayload payload) => payload.KindProblem();
}
