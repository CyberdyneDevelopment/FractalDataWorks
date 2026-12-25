using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>
/// A kind of resource that can be attached to a workspace.
/// </summary>
public interface IWorkspaceItemType : ITypeOption<int, WorkspaceItemTypeBase>
{
    /// <summary>
    /// Gets whether a workspace can own a resource of this kind, as opposed to only using it.
    /// </summary>
    /// <remarks>
    /// A workspace owns the data sets it sketched, so archiving the project takes them with it. It
    /// does not own the shared connection it reads through — that belongs to the platform and
    /// serves every other project too. Ownership is therefore a property of the kind, not a free
    /// choice at attach time, and attaching with the wrong relationship is a structured failure.
    /// </remarks>
    bool CanBeOwned { get; }

    /// <summary>
    /// Gets whether archiving the workspace that owns a resource of this kind releases it, so the workspace owns it no more.
    /// </summary>
    /// <remarks>
    /// A data set a workspace sketched is the workspace's and stays with it when the workspace is archived. A path or a
    /// container of a shared data store is the store's, lent to a workspace to own: a closed workspace cannot be the scope
    /// its writes are decided at, so archiving gives it back to the store (FDW-6967). The kind states which, so the
    /// archive asks the kind and never a list of kind names.
    /// </remarks>
    bool ReleasedOnArchive { get; }

    /// <summary>
    /// Gets whether releasing a resource of this kind from the workspace that owns it is decided by who may change what that owner owns
    /// (<c>IWorkspaceOwnedItemGate</c>, FDW-8121).
    /// </summary>
    /// <remarks>
    /// True for what is lent to a workspace out of something shared, a path or a container of a data store: detaching it, closing the workspace and
    /// deleting it each take it out of its owner's hands, so each asks the same decision a change of it does. False for what is the workspace's own.
    /// </remarks>
    bool ReleaseIsDecided { get; }

    /// <summary>
    /// Gets whether a promotion may move a resource of this kind from a Data Development workspace to a Permanent one (FDW-8982).
    /// </summary>
    /// <remarks>
    /// The kind states it, so a promotion asks the kind and never a list of kind names. True for what a finished piece of data work is made of
    /// (a data set, a data store, a path or a container of a store); false for what stays with the project that built it (a pipeline, a calculation,
    /// a data view). A kind that can be promoted is moved by the mover its owning package registers; a kind with no mover is refused, not skipped.
    /// </remarks>
    bool CanBePromoted { get; }

    /// <summary>
    /// Gets the kind whose things hold the things of this kind, or none when a thing of this kind is a member of its own domain (FDW-8740).
    /// </summary>
    /// <remarks>
    /// The kind states how its workspace links are found when the thing goes. A kind with no holder has a provider whose delete unplaces it. A kind with a holder is retired
    /// by the provider of that holder, in the unit of the write that deletes the holder or saves it without the thing. A holder that names a kind that is not registered, or
    /// states no type, is refused when the host starts.
    /// </remarks>
    WorkspaceLinkHolder? HeldBy { get; }

    /// <summary>Gets where a workspace's list of the items of this type comes from.</summary>
    WorkspaceItemListing Listing { get; }

    /// <summary>
    /// Gets a value indicating whether only the workspace's owner and its members reach the items of this type, each as far as their role says.
    /// </summary>
    /// <remarks>
    /// False for what a workspace shares with anyone who may open it: a platform permission over workspaces, or an open workspace, shows it. True for what is between the
    /// people of the workspace, such as a conversation: neither counts, and a role reaches it only by a right stated for the type itself, never by one stated for any type.
    /// </remarks>
    bool IsForMembersOnly { get; }
}
