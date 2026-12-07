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
public abstract class WorkspaceResourceKindBase
    : TypeOptionBase<WorkspaceResourceKindBase>, IWorkspaceResourceKind
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkspaceResourceKindBase"/> class the way 1.8.0 did, for a kind that does not state whether it can be promoted (FDW-9147).
    /// </summary>
    /// <remarks>
    /// The kind cannot be promoted: 1.8.0 promoted nothing, so a kind written against it keeps the behavior it had. A kind that can be promoted states <c>canBePromoted: true</c>
    /// through the other constructor and registers an <c>IWorkspaceResourceMover</c>.
    /// </remarks>
    /// <param name="name">The kind name. This is the value persisted in the database.</param>
    /// <param name="canBeOwned">Whether a workspace may own this kind, not merely use it.</param>
    /// <param name="releasedOnArchive">Whether archiving the workspace that owns a resource of this kind gives it back to where it came from.</param>
    /// <param name="releaseIsDecided">Whether releasing it from its owner is decided by who may change what the owner owns.</param>
    protected WorkspaceResourceKindBase(string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided)
        : this(name, canBeOwned, releasedOnArchive, releaseIsDecided, canBePromoted: false)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkspaceResourceKindBase"/> class.
    /// </summary>
    /// <param name="name">The kind name. This is the value persisted in the database.</param>
    /// <param name="canBeOwned">Whether a workspace may own this kind, not merely use it.</param>
    /// <param name="releasedOnArchive">Whether archiving the workspace that owns a resource of this kind gives it back to where it came from.</param>
    /// <param name="releaseIsDecided">Whether releasing it from its owner is decided by who may change what the owner owns.</param>
    /// <param name="canBePromoted">Whether a promotion may move a resource of this kind from a Data Development workspace to a Permanent one (FDW-8982). A kind written against 1.8.0 uses the constructor without it, which states false.</param>
    protected WorkspaceResourceKindBase(string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided, bool canBePromoted)
        : this(name, canBeOwned, releasedOnArchive, releaseIsDecided, canBePromoted, heldBy: null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkspaceResourceKindBase"/> class that states which kind holds its things (FDW-8740).</summary>
    /// <param name="name">The kind's name.</param>
    /// <param name="canBeOwned">Whether a workspace can own a resource of this kind.</param>
    /// <param name="releasedOnArchive">Whether archiving the owning workspace releases it.</param>
    /// <param name="releaseIsDecided">Whether releasing it is decided by who may change what its owner owns.</param>
    /// <param name="canBePromoted">Whether a promotion may move it.</param>
    /// <param name="heldBy">The kind whose things hold this kind's, or none when a thing of this kind is a member of its own domain.</param>
    protected WorkspaceResourceKindBase(
        string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided, bool canBePromoted, WorkspaceLinkHolder? heldBy)
        : base(name)
    {
        HeldBy = heldBy;
        CanBeOwned = canBeOwned;
        ReleasedOnArchive = releasedOnArchive;
        ReleaseIsDecided = releaseIsDecided;
        CanBePromoted = canBePromoted;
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
}
