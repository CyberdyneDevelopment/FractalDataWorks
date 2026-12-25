using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>
/// A data view attached to a workspace.
/// </summary>
/// <remarks>
/// Declared here because the workspaces domain owns the data view type itself.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemTypes), "DataView")]
public sealed class DataViewItemType : WorkspaceItemTypeBase
{
    /// <summary>The kind's name, which <c>workspace.WorkspaceResource.ResourceType</c> stores.</summary>
    public const string KindName = "DataView";

    /// <summary>Initializes a new instance of the <see cref="DataViewItemType"/> class.</summary>
    public DataViewItemType()
        : base(KindName, canBeOwned: true, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false, WorkspaceItemListing.Linked)
    {
    }
}
