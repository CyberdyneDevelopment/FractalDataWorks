using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>What the calling user may do with one workspace and its items, worked out once so a list is cut to what they may see without asking again for each item.</summary>
public sealed class WorkspaceItemAccess
{
    private readonly WorkspaceStanding? _standing;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemAccess"/> class.</summary>
    /// <param name="standing">The caller's standing in the workspace; none for a caller with no part in it.</param>
    public WorkspaceItemAccess(WorkspaceStanding? standing) => _standing = standing;

    /// <summary>Gets the access of someone who is shown nothing a workspace holds.</summary>
    public static WorkspaceItemAccess None { get; } = new(null);

    /// <summary>Gets whether the caller may change the workspace; none for a caller with no part in it.</summary>
    public bool? MayChangeWorkspace => Answer(WorkspaceQuestions.Write);

    /// <summary>Gets whether the caller decides who is in the workspace; none for a caller with no part in it.</summary>
    public bool? MayManageMembers => Answer(WorkspaceQuestions.ManageMembers);

    /// <summary>Gets whether the caller changes the workspace's roles and the types of item it holds; none for a caller with no part in it.</summary>
    public bool? MayManageRoles => Answer(WorkspaceQuestions.ManageRoles);

    /// <summary>What the caller may do with the items of a type.</summary>
    /// <param name="itemType">The item type's name, as a resource row states it.</param>
    /// <returns>The rights.</returns>
    public WorkspaceItemRights On(string itemType) => _standing is null ? WorkspaceItemRights.None : _standing.RightsOn(WorkspaceItemTypes.ByName(itemType));

    private bool? Answer(IWorkspaceQuestion question) => _standing is null ? null : question.Grants(_standing);
}
