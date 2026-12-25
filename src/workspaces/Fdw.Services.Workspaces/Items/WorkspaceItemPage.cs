using System;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Services.Workspaces;

/// <summary>One page of a workspace's items of a type.</summary>
/// <param name="Items">The items.</param>
/// <param name="HasMore">Whether more follow the page.</param>
public sealed record WorkspaceItemPage(IReadOnlyList<WorkspaceItem> Items, bool HasMore)
{
    /// <summary>Cuts the page that was asked for from every item of the type, for a source that reads them all: those the search finds, by name.</summary>
    /// <param name="all">Every item of the type the caller may see.</param>
    /// <param name="asked">What was asked for.</param>
    /// <returns>The page.</returns>
    public static WorkspaceItemPage Of(IEnumerable<WorkspaceItem> all, WorkspaceItemsAsked asked)
    {
        var rows = all
            .Where(item => string.IsNullOrWhiteSpace(asked.Search) || item.Name.Contains(asked.Search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Id)
            .Skip(asked.Skip)
            .Take(asked.Take + 1)
            .ToList();
        return new WorkspaceItemPage([.. rows.Take(asked.Take)], rows.Count > asked.Take);
    }
}
