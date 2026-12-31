using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>The movers this host registers, found by the kind they move (FDW-8982).</summary>
[ReturnsResultCodeRange(20000, 39999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IWorkspaceResourceMovers
{
    /// <summary>Finds the one mover of a kind.</summary>
    /// <param name="kind">The kind to move.</param>
    /// <returns>The mover; a failure when none is registered for the kind, or more than one is.</returns>
    Result<IWorkspaceResourceMover> Find(IWorkspaceItemType kind);
}
