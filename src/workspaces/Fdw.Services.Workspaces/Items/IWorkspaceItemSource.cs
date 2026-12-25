using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>Lists the items of one type in a workspace: registered by the package that owns the type, for a type whose items name their workspace on their own rows.</summary>
/// <remarks>
/// Registered with <c>TryAddEnumerable</c>. A type that states <c>WorkspaceItemListing.FromSource</c> has exactly one, and any other type none; the host is refused at
/// Initialize otherwise.
/// </remarks>
public interface IWorkspaceItemSource
{
    /// <summary>Gets the name of the item type whose items it lists.</summary>
    string ItemType { get; }

    /// <summary>Lists one page of the workspace's items of the type.</summary>
    /// <param name="asked">The workspace, the caller's rights on the type, and the page.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The page: only items the caller may see, each with what the caller may do with it. A read that fails is a failure and never a shorter page.</returns>
    Task<IGenericResult<WorkspaceItemPage>> List(WorkspaceItemsAsked asked, CancellationToken cancellationToken = default);
}
