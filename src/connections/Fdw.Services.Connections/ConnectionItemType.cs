using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>A connection attached to a workspace (FDW-10411).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemTypes), "Connection")]
public sealed class ConnectionItemType : WorkspaceItemTypeBase
{
    /// <summary>The kind's name, which <c>workspace.WorkspaceResource.ResourceType</c> stores.</summary>
    public const string KindName = "Connection";

    /// <summary>Initializes a new instance of the <see cref="ConnectionItemType"/> class.</summary>
    public ConnectionItemType()
        : base(KindName, canBeOwned: true, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false, WorkspaceItemListing.Linked)
    {
    }
}
