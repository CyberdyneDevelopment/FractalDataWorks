using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Reads the stored filters of a view and its parents as the one filter tree a query is narrowed by (FDW-2391).
/// </summary>
/// <remarks>
/// Each stored filter is the JSON of a <see cref="QueryFilterNode"/>, the shape a data route takes in its body. They are ANDed in the order
/// given, the topmost parent first. A stored filter that cannot be read is refused by naming the view; it is never skipped, because a
/// skipped filter would return rows the view is meant to exclude.
/// </remarks>
public static class StoredViewFilters
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Reads stored filters as one filter tree.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="storedFilters">The stored filter texts, topmost parent first; empty for a data set.</param>
    /// <param name="viewName">The name asked for, for a refusal.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>No filter for none, the filter itself for one, an AND of them for several; or the refusal.</returns>
    [ReturnsResultCodes(21001, 91010)]
    public static Result<QueryFilterNode?> Of<TOwner>(IReadOnlyList<string> storedFilters, string viewName, ILogger<TOwner> logger)
    {
        var nodes = new List<QueryFilterNode?>();
        foreach (var text in storedFilters)
        {
            var node = Read(text, viewName, logger);
            if (!node.HasSucceeded(out var nodeValue))
                return node.PassUp<QueryFilterNode?>();

            nodes.Add(nodeValue);
        }

        return (nodes.Count > 1 ? new QueryFilterNode { Logic = "And", Nodes = nodes } : nodes.SingleOrDefault()) is { } found ? Result<QueryFilterNode?>.Succeeded(found) : Result<QueryFilterNode?>.NoValue();
    }

    [ReturnsResultCodes(21001)]
    private static Result<QueryFilterNode> Read<TOwner>(string text, string viewName, ILogger<TOwner> logger)
    {
        try
        {
            var node = JsonSerializer.Deserialize<QueryFilterNode>(text, Json);
            return node is null
                ? Failure.From(DataQueryLog<TOwner>.ViewFilterInvalid(logger, viewName, "a stored filter is null, not a filter tree"))
                : Result<QueryFilterNode>.Succeeded(node);
        }
        catch (JsonException ex)
        {
            return Failure.From(DataQueryLog<TOwner>.ViewFilterInvalid(logger, viewName, $"a stored filter is not a valid filter tree: {ex.Message}"));
        }
    }
}
