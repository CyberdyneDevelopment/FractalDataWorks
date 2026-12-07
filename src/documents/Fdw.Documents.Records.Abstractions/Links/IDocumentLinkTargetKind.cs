using Fdw.Collections;
using Fdw.Services.Abstractions;

namespace Fdw.Documents.Records.Abstractions.Links;

/// <summary>A kind of target a document can be linked to that a package other than the record layer owns (FDW-8979).</summary>
public interface IDocumentLinkTargetKind : ITypeOption<int, DocumentLinkTargetKindBase>
{
    /// <summary>
    /// Gets the citation of the owning domain, the container its provider reads (for the data set domain, <c>data.DataSet</c>): where a link to this kind asks whether
    /// the target is there. Every option states one; a kind with no domain to ask is not declared here.
    /// </summary>
    Citation Cites { get; }
}
