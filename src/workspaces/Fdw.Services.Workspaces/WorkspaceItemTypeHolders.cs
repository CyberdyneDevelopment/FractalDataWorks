using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The check, made at Initialize, that every workspace resource kind says how its workspace links are found when a thing of it goes (FDW-8740): a kind with no holder is a
/// member of its own domain, and a kind with a holder names a registered kind that is not itself and is the only kind of that holder to claim the held type.
/// </summary>
public static class WorkspaceItemTypeHolders
{
    /// <summary>Checks the registered kinds.</summary>
    /// <param name="kinds">The registered workspace resource kinds.</param>
    /// <param name="logger">The logger the refusal is recorded with.</param>
    /// <returns>
    /// Success; otherwise <c>WorkspaceItemTypeHolderInvalid</c> for the first kind whose holder is not a registered kind, is the kind itself, or whose held type another kind
    /// of the same holder also states. No kind is skipped and none is given a holder.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result Check(IReadOnlyCollection<IWorkspaceItemType> kinds, ILogger logger)
    {
        foreach (var kind in kinds)
        {
            if (kind.HeldBy is not { } holder)
                continue;

            var reason = Reason(kind, holder, kinds);
            if (reason is not null)
                return Failure.From(
                    WorkspacesResultCodes.ByName("WorkspaceItemTypeHolderInvalid"), logger,
                    ResultDetails.Create("kind", kind.Name, "holder", holder.KindName, "reason", reason));
        }

        return Result.Succeeded();
    }

    private static string? Reason(IWorkspaceItemType kind, WorkspaceLinkHolder holder, IReadOnlyCollection<IWorkspaceItemType> kinds)
    {
        if (string.Equals(holder.KindName, kind.Name, StringComparison.Ordinal))
            return "a kind cannot hold itself";

        if (!kinds.Any(other => string.Equals(other.Name, holder.KindName, StringComparison.Ordinal)))
            return "no registered kind has that name";

        return kinds.Any(other => !ReferenceEquals(other, kind)
                && other.HeldBy is { } claimed
                && string.Equals(claimed.KindName, holder.KindName, StringComparison.Ordinal)
                && claimed.HeldType == holder.HeldType)
            ? "another kind of the same holder states the same held type"
            : null;
    }
}
