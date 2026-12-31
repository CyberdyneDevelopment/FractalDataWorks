using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>Decides what one workspace may hold and which roles it has, for the calling user: its owner, a Steward of it, or a holder of <c>workspaces:members</c>.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceContents
{
    /// <summary>Adds a role to a workspace, or changes the one of that name to what is stated.</summary>
    /// <param name="workspaceName">The workspace's name.</param>
    /// <param name="role">The role, with every right it is to have: a right it had and that is not stated is taken from it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The workspace as it now stands, or the refusal.</returns>
    /// <remarks>A change that lets the people who hold the role do more passes the gate every other grant of standing does.</remarks>
    Task<Result<IWorkspaceImplementationConfiguration>> SaveRole(string workspaceName, StatedRole role, CancellationToken cancellationToken = default);

    /// <summary>Removes a role from a workspace.</summary>
    /// <param name="workspaceName">The workspace's name.</param>
    /// <param name="role">The role's name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success; a conflict when a member holds the role, someone has asked for it or whoever joins is given it.</returns>
    Task<Result> RemoveRole(string workspaceName, string role, CancellationToken cancellationToken = default);

    /// <summary>Lets a workspace hold items of a type.</summary>
    /// <param name="workspaceName">The workspace's name.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The workspace as it now stands, also when it already held the type; or the refusal.</returns>
    Task<Result<IWorkspaceImplementationConfiguration>> AllowItemType(string workspaceName, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Takes a type off what a workspace may hold.</summary>
    /// <param name="workspaceName">The workspace's name.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success; a conflict while the workspace holds an item of the type.</returns>
    Task<Result> RemoveItemType(string workspaceName, string itemType, CancellationToken cancellationToken = default);
}
