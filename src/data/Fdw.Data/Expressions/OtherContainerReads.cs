using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;

namespace Fdw.Data;

/// <summary>
/// What a query reads besides the container it queries: the targets and sources of its joins, and the containers of its related rows conditions, in its filter and
/// in a gathered join's filter.
/// </summary>
public static class OtherContainerReads
{
    /// <summary>Lists every container a query reads besides the one it queries; a container it reads twice is listed twice.</summary>
    /// <param name="filter">The query's filter.</param>
    /// <param name="joins">The query's joins; a command that hands out no list states none.</param>
    /// <returns>The container names.</returns>
    public static IEnumerable<string> All(IFilterExpression? filter, IReadOnlyList<IJoinExpression>? joins) =>
        Stated(joins).SelectMany(join => join.SourceContainerName is { } source ? new[] { join.TargetContainerName, source } : [join.TargetContainerName])
            .Concat(Related(filter?.Root))
            .Concat(Stated(joins).SelectMany(join => Related(join.Gathered?.Filter)));

    /// <summary>
    /// Finds the first other container a query reads through a gathered join or a related rows condition. A connection that reads one container per request asks here,
    /// so that it refuses such a query and never answers it as though the addition were not there.
    /// </summary>
    /// <param name="filter">The query's filter.</param>
    /// <param name="joins">The query's joins; a command that hands out no list states none.</param>
    /// <returns>The container's name, or <see langword="null"/> when the query states neither.</returns>
    public static string? First(IFilterExpression? filter, IReadOnlyList<IJoinExpression>? joins) =>
        Stated(joins).Where(join => join.Gathered is not null).Select(join => join.TargetContainerName).Concat(Related(filter?.Root)).FirstOrDefault();

    private static IReadOnlyList<IJoinExpression> Stated(IReadOnlyList<IJoinExpression>? joins) => joins ?? [];

    private static IEnumerable<string> Related(IFilterNode? node) => node is null ? [] : FilterNodeKinds.RelatedContainers(node);
}
