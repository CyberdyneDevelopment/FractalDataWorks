using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Links;

/// <summary>The kinds of target a document can be linked to that a package other than the record layer owns (FDW-8979).</summary>
/// <remarks>
/// Options attach themselves: the package that owns a workspace, a data set, a data store or a pipeline declares its option against this collection. The record layer's
/// own kinds, Document and Record, stay <see cref="LinkTargetKinds"/>. Nothing dispatches on a kind's name with a switch; the check is read off the option.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(DocumentLinkTargetKindBase), typeof(IDocumentLinkTargetKind), typeof(DocumentLinkTargetKinds))]
public abstract partial class DocumentLinkTargetKinds : TypeCollectionBase<DocumentLinkTargetKindBase, IDocumentLinkTargetKind>
{
}
