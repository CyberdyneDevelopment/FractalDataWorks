using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Lineage;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Checks lineage requests and refuses each bad one with the reason a caller can act on.</summary>
internal static class LineageRequests
{
    private const string NeighbourhoodKinds = "DataSet,Pipeline";
    private const string SearchKinds = "DataSet,DataStore,Pipeline";
    private const string ContainsMatch = "contains";
    private const string StartsWithMatch = "startsWith";

    /// <summary>Checks a neighbourhood request: the node, the direction and the depth are required.</summary>
    [ReturnsResultCodes(20004, 91010)]
    public static Result<LineageNeighbourhoodQuery> Neighbourhood(LineageNeighbourhoodRequest request, WorkspaceLimits limits, ILogger logger)
    {
        var problem = NodeProblem(request.Node, "node", allowPipeline: true);
        if (problem is null) problem = DepthProblem(request.Depth, limits.LineageMaxDepth);
        if (problem is not null) return MapRequestRefusals.Invalid<LineageNeighbourhoodQuery>(logger, problem);

        var direction = Direction(request.Direction);
        if (direction is null)
        {
            return MapRequestRefusals.Invalid<LineageNeighbourhoodQuery>(
                logger, $"direction '{request.Direction}' is not one of {string.Join(", ", LineageDirections.All().Where(d => d.IncludesUpstream || d.IncludesDownstream).Select(d => d.Wire))}; it is required");
        }

        var kinds = LineageKindSelection.Parse(request.Kinds, NeighbourhoodKinds, pipelinesAreNodes: false, logger);
        return !kinds.HasSucceeded(out var kindsValue)
            ? kinds.PassUp<LineageNeighbourhoodQuery>()
            : Result<LineageNeighbourhoodQuery>.Succeeded(new LineageNeighbourhoodQuery(request.Node!.Trim(), direction, request.Depth!.Value, kindsValue!));
    }

    /// <summary>Checks a groups request: the grouping is required and must be one of the two, and a limit has to match the grouping.</summary>
    [ReturnsResultCodes(20004, 91010)]
    public static Result<LineageGroupsAsk> Groups(LineageGroupsRequest request, ILogger logger)
    {
        var groupBy = request.GroupBy?.Trim();
        var valid = $"{LineageGroups.ByCategory}, {LineageGroups.ByTag}";
        if (string.IsNullOrEmpty(groupBy))
            return MapRequestRefusals.Invalid<LineageGroupsAsk>(logger, $"groupBy is required: one of {valid}");

        var byCategory = string.Equals(groupBy, LineageGroups.ByCategory, StringComparison.OrdinalIgnoreCase);
        var byTag = string.Equals(groupBy, LineageGroups.ByTag, StringComparison.OrdinalIgnoreCase);
        if (!byCategory && !byTag)
            return MapRequestRefusals.Invalid<LineageGroupsAsk>(logger, $"groupBy '{request.GroupBy}' is not one of {valid}");

        if (byTag && !string.IsNullOrEmpty(request.Category))
            return MapRequestRefusals.Invalid<LineageGroupsAsk>(logger, "category limits a grouping by category; with groupBy=tag name a tag instead");

        if (byCategory && !string.IsNullOrEmpty(request.Tag))
            return MapRequestRefusals.Invalid<LineageGroupsAsk>(logger, "tag limits a grouping by tag; with groupBy=category name a category instead");

        var containers = ContainerGroups(request, byTag, logger);
        return !containers.HasSucceeded(out var containersValue)
            ? containers.PassUp<LineageGroupsAsk>()
            : Result<LineageGroupsAsk>.Succeeded(new LineageGroupsAsk(
                byCategory ? LineageGroups.ByCategory : LineageGroups.ByTag,
                string.IsNullOrEmpty(request.Category) ? null : request.Category,
                string.IsNullOrEmpty(request.Tag) ? null : request.Tag,
                containersValue));
    }

    // Grouping by tag needs the caller to say where containers sit; grouping by category has no such choice and refuses one.
    [ReturnsResultCodes(20004)]
    private static Result<bool> ContainerGroups(LineageGroupsRequest request, bool byTag, ILogger logger)
    {
        var chosen = request.ContainerGroups?.Trim();
        if (!byTag)
        {
            return string.IsNullOrEmpty(chosen)
                ? Result<bool>.Succeeded(false)
                : MapRequestRefusals.Invalid<bool>(logger, "containerGroups chooses where containers sit when grouping by tag; with groupBy=category they sit in their data store path");
        }

        if (string.Equals(chosen, LineageGroups.ContainersByStorePath, StringComparison.OrdinalIgnoreCase)) return Result<bool>.Succeeded(false);
        if (string.Equals(chosen, LineageGroups.ContainersByStoreTags, StringComparison.OrdinalIgnoreCase)) return Result<bool>.Succeeded(true);

        return MapRequestRefusals.Invalid<bool>(
            logger, $"containerGroups is required with groupBy=tag: one of {LineageGroups.ContainersByStorePath}, {LineageGroups.ContainersByStoreTags}");
    }

    /// <summary>Checks a search request: the text is required; the count is held to its maximum.</summary>
    [ReturnsResultCodes(20004, 91010)]
    public static Result<LineageSearchQuery> Search(LineageSearchRequest request, WorkspaceLimits limits, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(request.Q))
            return MapRequestRefusals.Invalid<LineageSearchQuery>(logger, "q is required: the text to find in names");

        var take = limits.LineageSearchDefaultTake;
        if (request.Take.HasValue) take = request.Take.Value;
        if (take < 1 || take > limits.LineageSearchMaxTake)
            return MapRequestRefusals.Invalid<LineageSearchQuery>(logger, $"take {take} is outside 1 to {limits.LineageSearchMaxTake}");

        var skip = request.Skip.HasValue ? request.Skip.Value : 0;
        if (skip < 0)
            return MapRequestRefusals.Invalid<LineageSearchQuery>(logger, $"skip {skip} is below 0");

        var matchProblem = MatchProblem(request.Match, out var startsWith);
        if (matchProblem is not null) return MapRequestRefusals.Invalid<LineageSearchQuery>(logger, matchProblem);

        var kinds = LineageKindSelection.Parse(request.Kinds, SearchKinds, pipelinesAreNodes: true, logger);
        return !kinds.HasSucceeded(out var kindsValue)
            ? kinds.PassUp<LineageSearchQuery>()
            : Result<LineageSearchQuery>.Succeeded(new LineageSearchQuery(request.Q.Trim(), kindsValue!, take, skip, startsWith));
    }

    /// <summary>Checks a path request: both ends are required and are data sets or data stores.</summary>
    [ReturnsResultCodes(20004)]
    public static Result<LineagePathQuery> Path(LineagePathRequest request, WorkspaceLimits limits, ILogger logger)
    {
        var problem = NodeProblem(request.From, "from", allowPipeline: false);
        if (problem is null) problem = NodeProblem(request.To, "to", allowPipeline: false);
        if (problem is not null) return MapRequestRefusals.Invalid<LineagePathQuery>(logger, problem);

        var maxDepth = limits.LineageMaxPathDepth;
        if (request.MaxDepth.HasValue) maxDepth = request.MaxDepth.Value;
        if (maxDepth < 1 || maxDepth > limits.LineageMaxPathDepth)
            return MapRequestRefusals.Invalid<LineagePathQuery>(logger, $"maxDepth {maxDepth} is outside 1 to {limits.LineageMaxPathDepth}");

        return Result<LineagePathQuery>.Succeeded(new LineagePathQuery(request.From!.Trim(), request.To!.Trim(), maxDepth));
    }

    // Contains is the default; a word that is neither of the two is refused, never read as one of them.
    private static string? MatchProblem(string? match, out bool startsWith)
    {
        startsWith = false;
        if (string.IsNullOrWhiteSpace(match)) return null;

        var wanted = match.Trim();
        if (string.Equals(wanted, StartsWithMatch, StringComparison.OrdinalIgnoreCase))
        {
            startsWith = true;
            return null;
        }

        return string.Equals(wanted, ContainsMatch, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"match '{match}' is not one of {ContainsMatch}, {StartsWithMatch}";
    }

    private static string? NodeProblem(string? node, string parameter, bool allowPipeline)
    {
        if (string.IsNullOrWhiteSpace(node))
        {
            return $"{parameter} is required: the id of a data set, data store or container{(allowPipeline ? ", or a pipeline" : string.Empty)}, as Kind:id";
        }

        if (!MapNodeIds.TryParse(node.Trim(), out var kind, out _))
            return $"{parameter} '{node}' is not a node id (Kind:id)";

        var traced = kind is MapKinds.DataSet or MapKinds.DataStore or MapKinds.Container || (allowPipeline && string.Equals(kind, MapKinds.Pipeline, StringComparison.Ordinal));
        return traced ? null : $"{parameter} '{node}' is a {kind}, which the lineage does not trace";
    }

    private static string? DepthProblem(int? depth, int maxDepth)
    {
        if (depth is null) return $"depth is required: a whole number from 1 to {maxDepth}";
        return depth >= 1 && depth <= maxDepth ? null : $"depth {depth} is outside 1 to {maxDepth}";
    }

    // The word must match exactly: a miss is NotFound, which is no direction, so there is no default to fall back to.
    private static ILineageDirection? Direction(string? wire)
    {
        if (string.IsNullOrWhiteSpace(wire)) return null;

        var found = LineageDirections.ByWire(wire.Trim());
        return ReferenceEquals(found, LineageDirections.NotFound) ? null : found;
    }
}
