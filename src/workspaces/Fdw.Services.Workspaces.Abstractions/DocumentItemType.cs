using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>A document put in a workspace (FDW-8981).</summary>
/// <remarks>The document record names the workspace it belongs to, so the documents service lists them; a document is uploaded into a workspace, not attached to one.</remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemTypes), "Document")]
public sealed class DocumentItemType : WorkspaceItemTypeBase
{
    /// <summary>The type's name.</summary>
    public const string KindName = "Document";

    /// <summary>Initializes a new instance of the <see cref="DocumentItemType"/> class.</summary>
    public DocumentItemType()
        : base(KindName, canBeOwned: false, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false, WorkspaceItemListing.FromSource)
    {
    }
}
