using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>A pipeline a document can be linked to (FDW-8979): there when its row in <c>pipe.Pipeline</c> is current (FDW-8973).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentLinkTargetKinds), "Pipeline")]
public sealed class PipelineDocumentLinkTargetKind : DocumentLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineDocumentLinkTargetKind"/> class.</summary>
    public PipelineDocumentLinkTargetKind()
        : base("Pipeline")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("pipe.Pipeline");
}
