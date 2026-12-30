using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Services.Abstractions;

namespace Fdw.Data.DataSets;

/// <summary>A data set a document can be linked to (FDW-8979): there when its row in <c>data.DataSet</c> is current.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentLinkTargetKinds), "DataSet")]
public sealed class DataSetDocumentLinkTargetKind : DocumentLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetDocumentLinkTargetKind"/> class.</summary>
    public DataSetDocumentLinkTargetKind()
        : base("DataSet")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("data.DataSet");
}
