using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>The check, made at Initialize, that a workspace can list the items of every type the host has.</summary>
public static class WorkspaceItemSources
{
    /// <summary>Checks the registered item types against the registered sources.</summary>
    /// <param name="itemTypes">The registered item types.</param>
    /// <param name="sources">The names of the item types the registered sources list, one for each source.</param>
    /// <param name="logger">The logger the refusal is recorded with.</param>
    /// <returns>
    /// Success; otherwise <c>WorkspaceItemSourceInvalid</c> for a type that says its package lists it and has no source or several, a source of a type that is listed another
    /// way or that nobody registered, or a part of a type that is not registered or is a part itself.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result Check(IReadOnlyCollection<IWorkspaceItemType> itemTypes, IReadOnlyCollection<string> sources, ILogger logger)
    {
        foreach (var itemType in itemTypes)
        {
            var reason = Reason(itemType, itemTypes, sources.Count(source => string.Equals(source, itemType.Name, StringComparison.Ordinal)));
            if (reason is not null) return Refused(itemType.Name, reason, logger);
        }

        var unknown = sources.FirstOrDefault(source => !itemTypes.Any(itemType => string.Equals(itemType.Name, source, StringComparison.Ordinal)));
        return unknown is null ? Result.Succeeded() : Refused(unknown, "a source is registered for it and no item type has that name", logger);
    }

    private static string? Reason(IWorkspaceItemType itemType, IReadOnlyCollection<IWorkspaceItemType> itemTypes, int sources)
    {
        if (itemType.Listing.ReadByOwnSource)
            return sources == 1 ? null : $"its package lists it, and {sources} sources are registered for it instead of one";
        if (sources > 0) return "a source is registered for it, and its items are linked by the workspace";
        if (itemType.Listing.PartOf is not { } whole) return null;

        var found = itemTypes.FirstOrDefault(other => string.Equals(other.Name, whole, StringComparison.Ordinal));
        if (found is null) return $"it is part of {whole}, and no item type has that name";

        return found.Listing.PartOf is null ? null : $"it is part of {whole}, which is itself part of another type";
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result Refused(string itemType, string reason, ILogger logger)
        => Failure.From(WorkspacesResultCodes.ByName("WorkspaceItemSourceInvalid"), logger, ResultDetails.Create("itemType", itemType, "reason", reason));
}
