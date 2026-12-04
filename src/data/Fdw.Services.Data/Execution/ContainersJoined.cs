using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;

namespace Fdw.Services.Data.Execution;

/// <summary>
/// The containers other than its own that a command reads: the ones a query joins (FDW-4328), stacks as a union (FDW-6946) or tests for related rows (FDW-8143).
/// </summary>
/// <remarks>
/// The translator finds a join target by name among the containers of the primary container's store, so a command that joins needs those containers
/// resolved with its own. A container name is unique within its path, not within a store (FDW-8880), and a command states its other containers by name, so a name two paths hold is refused by the translator with the paths listed.
/// </remarks>
public static class ContainersJoined
{
    /// <summary>Gets the names of the other containers <paramref name="command"/> reads, once each.</summary>
    /// <param name="command">The command.</param>
    /// <param name="container">The container the command is run on, which is not counted among them.</param>
    /// <returns>The targets and sources of its joins, the containers of its union and of its related rows conditions; none for a command that has none of them.</returns>
    public static IReadOnlyList<string> By(IGenericCommand command, string container)
    {
        if (command is not IQueryCommand query)
            return [];

        // The containers a union stacks are found the same way as a join's target (FDW-6946), and so are those a related rows condition reads (FDW-8143).
        IEnumerable<string?> unions = query.Unions is { Count: > 0 } branches ? branches.Select(branch => branch.ContainerName) : [];
        return [.. OtherContainerReads.All(query.Filter, query.Joins)
            .Cast<string?>()
            .Concat(unions)
            .Where(name => !string.IsNullOrWhiteSpace(name) && !string.Equals(name, container, StringComparison.Ordinal))
            .Select(name => name!)
            .Distinct(StringComparer.Ordinal)];
    }
}
