using Fdw.Collections;
using Fdw.Services.Abstractions;

namespace Fdw.Documents.Records.Abstractions.Links;

/// <summary>Base class for the kinds of target a document can be linked to that another package owns (FDW-8979).</summary>
/// <remarks>
/// No id is passed: <see cref="TypeOptionBase{TBase}"/> derives one from the option's fully qualified type name, so the package that owns a target declares its own kind.
/// The kind's name is the part of this contract that must not change once links exist: <c>doc.DocumentLink.TargetKind</c> stores it.
/// </remarks>
public abstract class DocumentLinkTargetKindBase : TypeOptionBase<DocumentLinkTargetKindBase>, IDocumentLinkTargetKind
{
    /// <summary>Initializes a new instance of the <see cref="DocumentLinkTargetKindBase"/> class.</summary>
    /// <param name="name">The kind name, which a link states as its target kind.</param>
    protected DocumentLinkTargetKindBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract Citation Cites { get; }
}
