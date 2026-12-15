using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Moves one kind of item from the workspace that owns it to another: a seam the package that owns the kind registers (FDW-8982).</summary>
/// <remarks>
/// The workspaces package declares it and each owning package registers its own, in its three-phase registration, so the promotion service names no kind. The
/// service retires the item's <c>Owns</c> row in the unit before it asks the mover to move; the mover writes what its kind needs so the target owns it.
/// </remarks>
public interface IWorkspaceResourceMover
{
    /// <summary>Gets the kind this mover moves.</summary>
    IWorkspaceResourceKind Kind { get; }

    /// <summary>Reads and judges one item's move, writing nothing.</summary>
    /// <param name="request">The item and the two workspaces.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The prepared move; a failure when something the move needs cannot be read, passed up as it is.</returns>
    Task<IGenericResult<IPreparedMove>> Prepare(PromotionMoveRequest request, CancellationToken cancellationToken = default);
}
