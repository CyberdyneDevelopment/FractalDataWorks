using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Data;

/// <summary>A data store a document can be linked to (FDW-8979): there when its row in <c>data.DataStore</c> is current.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentLinkTargetKinds), "DataStore")]
public sealed class DataStoreDocumentLinkTargetKind : DocumentLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DataStoreDocumentLinkTargetKind"/> class.</summary>
    public DataStoreDocumentLinkTargetKind()
        : base("DataStore")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("data.DataStore");
}
