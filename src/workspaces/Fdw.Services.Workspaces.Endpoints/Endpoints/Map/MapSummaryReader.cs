using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Counts what a map scope holds from the domain tables alone: one count each for the kinds the platform lists, nothing read or composed.</summary>
/// <remarks>
/// <para>
/// A scope that is a list of attachments (a workspace) is counted from that list. Everything is counted by one query per
/// kind that asks the store for the total of the domain table, so the cost does not grow with the estate. The counts are
/// of domain rows, so a data store the platform itself declares is counted though a list of stores leaves it out.
/// </para>
/// <para>
/// Connections, quality rules and schedules are the platform's own members, counted from their domain tables in the
/// everything scope only: a workspace scope holds none of them and an organization scope is chosen by reading pipelines.
/// </para>
/// <para>
/// What this does not count is named, not zeroed: kinds whose rows are children of another object (paths, containers,
/// fields, stages, branch paths, field transformations), workspaces (whether the caller may see one is decided per workspace
/// by the access policy, which a total of the table cannot honour), every relation (an edge is derived from reading the
/// objects), and any kind of an organization scope (which is chosen by reading pipelines).
/// </para>
/// </remarks>
internal static class MapSummaryReader
{
    // The kinds the map can hold, in the order a client lists them; each is counted here or named as not counted.
    private static readonly string[] CountedKinds = [MapKinds.DataSet, MapKinds.DataStore, MapKinds.Pipeline];

    private static readonly string[] OtherKinds =
    [
        "Workspace", "Path", "Container", "ContainerField", "DataSetField", "Stage", "BranchPath", "FieldTransformation",
    ];

    private static readonly string[] Relations =
    [
        MapRelations.ConsumedBy, MapRelations.Produces, MapRelations.StoredIn, MapRelations.PartOf, MapRelations.DerivedFrom, MapRelations.RelatesTo,
    ];

    /// <summary>Counts what the scope holds.</summary>
    /// <param name="selection">The scope.</param>
    /// <param name="counts">Counts a kind from its domain table.</param>
    /// <param name="logger">Records a kind that cannot be counted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<MapSummaryResponse>> Count(
        MapSelection selection, MapKindCounts counts, ILogger logger, CancellationToken cancellationToken = default)
    {
        var scope = selection.Describe();
        var isOrganization = string.Equals(scope.Kind, MapScopeKinds.Organization, StringComparison.Ordinal);
        var isEverything = string.Equals(scope.Kind, MapScopeKinds.Everything, StringComparison.Ordinal);
        var summary = new MapSummaryResponse { Scope = scope };
        foreach (var kind in CountedKinds)
        {
            var count = isOrganization
                ? Result<int?>.NoValue()
                : await CountKind(kind, selection, counts, logger, cancellationToken).ConfigureAwait(false);
            if (!count.HasSucceeded(out var countValue)) return count.PassUp<MapSummaryResponse>();

            Note(summary.Nodes, summary.NotCounted, "nodes", kind, countValue);
        }

        var platform = await CountPlatformKinds(summary, isEverything, counts, logger, cancellationToken).ConfigureAwait(false);
        if (!platform.HasSucceeded(out _)) return platform;

        foreach (var kind in OtherKinds)
            Note(summary.Nodes, summary.NotCounted, "nodes", kind, null);

        foreach (var relation in Relations)
            Note(summary.Edges, summary.NotCounted, "edges", relation, null);

        return Result<MapSummaryResponse>.Succeeded(summary);
    }

    /// <summary>One query for a domain table's total: a page of one row is asked for, and only its total is read.</summary>
    /// <typeparam name="TDomain">The domain's record.</typeparam>
    /// <param name="records">The domain list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The total, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<int?>> Total<TDomain>(IDomainRecordProvider<TDomain> records, CancellationToken cancellationToken = default)
        where TDomain : DomainConfiguration
        => Total(records, null, cancellationToken);

    /// <summary>One query for the total of the domain rows a filter keeps: a page of one row is asked for, and only its total is read.</summary>
    /// <typeparam name="TDomain">The domain's record.</typeparam>
    /// <param name="records">The domain list.</param>
    /// <param name="filter">The rows counted; none counts every row.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The total, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<int?>> Total<TDomain>(IDomainRecordProvider<TDomain> records, IFilterExpression? filter, CancellationToken cancellationToken = default)
        where TDomain : DomainConfiguration
    {
        var page = await records.Get(new DomainQuery(filter, null, 0, 1, true, null), cancellationToken).ConfigureAwait(false);
        return !page.HasSucceeded(out var pageValue)
            ? page.PassUp<int?>()
            : (pageValue!.Total) is { } found ? Result<int?>.Succeeded(found) : Result<int?>.NoValue();
    }

    // Connections, quality rules and schedules: the platform's own members, counted only when the scope is everything.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<MapSummaryResponse>> CountPlatformKinds(
        MapSummaryResponse summary, bool isEverything, MapKindCounts counts, ILogger logger, CancellationToken cancellationToken)
    {
        foreach (var kind in MapKindCounts.PlatformKinds)
        {
            var count = isEverything
                ? await counts.Count(kind, logger, cancellationToken).ConfigureAwait(false)
                : Result<int?>.NoValue();
            if (!count.HasSucceeded(out var countValue)) return count.PassUp<MapSummaryResponse>();

            Note(summary.Nodes, summary.NotCounted, "nodes", kind, countValue);
        }

        return Result<MapSummaryResponse>.Succeeded(summary);
    }

    // A scope that lists what it holds is counted from the list; otherwise the kind's domain table is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Task<Result<int?>> CountKind(
        string kind, MapSelection selection, MapKindCounts counts, ILogger logger, CancellationToken cancellationToken)
        => selection.Held(kind) is { } held
            ? Task.FromResult<Result<int?>>(Result<int?>.Succeeded(held.Distinct().Count()))
            : counts.Count(kind, logger, cancellationToken);

    private static void Note(IDictionary<string, int?> counts, List<string> notCounted, string section, string key, int? count)
    {
        counts[key] = count;
        if (count is null) notCounted.Add(section + "." + key);
    }
}
