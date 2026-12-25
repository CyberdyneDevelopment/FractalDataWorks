using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// A data store attached to a workspace.
/// </summary>
/// <remarks>
/// Declared here rather than in the workspaces package because this package owns the data store.
/// A host that has not referenced data stores cannot attach one to a workspace.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemTypes), "DataStore")]
public sealed class DataStoreItemType : WorkspaceItemTypeBase
{
    /// <summary>The kind's name, which <c>workspace.WorkspaceResource.ResourceType</c> stores.</summary>
    public const string KindName = "DataStore";

    /// <summary>Initializes a new instance of the <see cref="DataStoreItemType"/> class.</summary>
    /// <remarks>
    /// <para>
    /// Why <c>canBeOwned: true</c> (FDW-8980): a data store is placed in a workspace as owned when it is made (<c>DefaultWorkspacePlacement</c> writes an <c>Owns</c> link for it, as for
    /// every placed kind), a team develops stores in a workspace, and a finished one is promoted into another workspace by moving that link. The kind used to say <c>false</c> while placement
    /// wrote the link anyway; nothing that decides anything reads a store's own link, so the kind was the statement out of line.
    /// </para>
    /// <para>
    /// Why <c>releasedOnArchive: false</c>: a data store is the shared place other workspaces read through, so archiving the workspace that owns it does not take its link away. Its
    /// paths and containers are owned one by one (<see cref="DataPathItemType"/>, <see cref="DataContainerItemType"/>) and are released on archive. Why
    /// <c>releaseIsDecided: false</c>: releasing a store's link is not decided by who may change what the owner owns.
    /// </para>
    /// </remarks>
    public DataStoreItemType()
        : base(KindName, canBeOwned: true, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: true, WorkspaceItemListing.Linked)
    {
    }
}
