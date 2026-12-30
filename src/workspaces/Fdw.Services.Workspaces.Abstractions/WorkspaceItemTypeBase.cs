using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>
/// Base class for the kinds of resource that can be attached to a workspace.
/// </summary>
/// <remarks>
/// No id is passed. <see cref="TypeOptionBase{TBase}"/> derives one from the option's fully
/// qualified type name, which is what makes options declarable from the packages that own their
/// resources — there is no central place handing out non-colliding numbers, and none is needed.
///
/// Nothing persists the derived id. <c>workspace.WorkspaceResource.ResourceType</c> stores the
/// kind's name, so the name is the part of this contract that must not change once rows exist.
/// </remarks>
public abstract class WorkspaceItemTypeBase
    : TypeOptionBase<WorkspaceItemTypeBase>, IWorkspaceItemType
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeBase"/> class.</summary>
    /// <param name="name">The type's name. This is the value persisted in the database.</param>
    /// <param name="canBeOwned">Whether a workspace may own an item of this type, not merely use it.</param>
    /// <param name="releasedOnArchive">Whether archiving the workspace that owns an item of this type gives it back to where it came from.</param>
    /// <param name="releaseIsDecided">Whether releasing it from its owner is decided by who may change what the owner owns.</param>
    /// <param name="canBePromoted">Whether a promotion may move an item of this type into a workspace that accepts promotions (FDW-8982).</param>
    /// <param name="listing">Where a workspace's list of the items comes from; stated by every type.</param>
    /// <param name="heldBy">The type whose things hold this type's (FDW-8740), or none when a thing of this type is a member of its own domain.</param>
    /// <param name="isForMembersOnly">Whether only the workspace's owner and members reach the items.</param>
    protected WorkspaceItemTypeBase(
        string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided, bool canBePromoted, WorkspaceItemListing listing,
        WorkspaceLinkHolder? heldBy = null, bool isForMembersOnly = false)
        : base(name)
    {
        CanBeOwned = canBeOwned;
        ReleasedOnArchive = releasedOnArchive;
        ReleaseIsDecided = releaseIsDecided;
        CanBePromoted = canBePromoted;
        Listing = listing;
        HeldBy = heldBy;
        IsForMembersOnly = isForMembersOnly;
    }

    /// <inheritdoc />
    public bool CanBeOwned { get; }

    /// <inheritdoc />
    public bool ReleasedOnArchive { get; }

    /// <inheritdoc />
    public bool ReleaseIsDecided { get; }

    /// <inheritdoc />
    public bool CanBePromoted { get; }

    /// <inheritdoc />
    public WorkspaceLinkHolder? HeldBy { get; }

    /// <inheritdoc />
    public WorkspaceItemListing Listing { get; }

    /// <inheritdoc />
    public bool IsForMembersOnly { get; }
}
