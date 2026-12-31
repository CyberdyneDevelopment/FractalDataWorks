using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>Lists what a workspace holds, one type at a time, whichever package the items belong to.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceItems
{
    /// <summary>Lists one page of a workspace's items of a type for the calling user.</summary>
    /// <param name="workspaceName">The workspace's name.</param>
    /// <param name="query">The item type, the search and the page.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The page. A type this host does not have, or the workspace does not hold, is refused; a workspace the caller may not view is answered as one that does not exist.
    /// </returns>
    Task<Result<WorkspaceItemPage>> List(string workspaceName, WorkspaceItemsQuery query, CancellationToken cancellationToken = default);

    /// <summary>Tells whether a workspace holds any item of a type, whoever may see it.</summary>
    /// <param name="workspace">The workspace, with its resources loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether it does, or the failure of the read.</returns>
    Task<Result<bool>> HoldsAny(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);
}
