using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// The fields out of a Graph data set read from the rows of its fields-out output (FDW-8516): each current field takes the value of the output field that
/// feeds it and is laid out under its own name, so a field fed under another name is answered, and a row holds the fields out and nothing else.
/// </summary>
/// <remarks>
/// A field a feed cannot supply is refused by name and no row is answered: a field out that nothing feeds in a bound graph, one fed by a component other than
/// the one that carries the fields out, and a feed no row of the output carries. A field the data set calculates (<c>CalculationName</c>) has no feed and no
/// calculation runs on a graph read, so it is answered from the output column of its own name, and refused naming it when the output carries none (FDW-8658).
/// A filter or an ordering that names a column which is not one of the fields out is refused by name, never answered as no rows (<see cref="Names"/>).
/// </remarks>
internal static class GraphFieldsOut
{
    /// <summary>Lays the rows of the fields-out output out as the fields out of the data set.</summary>
    /// <param name="graph">The bound Graph data set.</param>
    /// <param name="rows">The rows of its fields-out output, under the names that output gives its fields.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The rows as the fields out, or the refusal.</returns>
    internal static IGenericResult<List<Dictionary<string, object?>>> Apply(
        IGraphDataSetConfiguration graph, IEnumerable<IDictionary<string, object?>> rows, ILogger logger)
    {
        var feeds = Feeds(graph, logger);
        if (feeds.IsFailure || feeds.Value is not { } fed)
            return feeds.ToNewResult<List<Dictionary<string, object?>>>();

        var laid = new List<Dictionary<string, object?>>();
        foreach (var row in rows)
        {
            var carried = new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase);
            var answered = new Dictionary<string, object?>(fed.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (field, feed) in fed)
            {
                if (!carried.TryGetValue(feed, out var value))
                    return Missing(graph, field, feed, logger);

                answered[field.Name] = value;
            }

            laid.Add(answered);
        }

        return GenericResult<List<Dictionary<string, object?>>>.Success(laid);
    }

    /// <summary>Refuses a filter condition or an ordering field that is not one of the fields out of the data set, before its graph runs.</summary>
    /// <param name="graph">The Graph data set.</param>
    /// <param name="filter">The filter of the read: the data set's own and the caller's.</param>
    /// <param name="command">The read, for its ordering.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the refusal naming the first column asked that is not a field out.</returns>
    internal static IGenericResult Names(IGraphDataSetConfiguration graph, IFilterExpression? filter, IDataCommand command, ILogger logger)
    {
        var known = graph.GraphFields.Where(field => field.IsCurrent && !field.IsDeleted).Select(field => field.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var asked = ConditionNames(filter).Concat((command as IQueryCommand)?.Ordering?.OrderedFields.Select(ordered => ordered.PropertyName) ?? []);
        return asked.FirstOrDefault(name => !known.Contains(name)) is { } unknown
            ? GenericResult.Failure(
                DataServiceResultCodes.ByName("GraphDataSetFieldNotFound"), logger,
                ResultDetails.Create("field", unknown, "dataSet", graph.Name))
            : GenericResult.Success();
    }

    // The field every condition of the filter names.
    private static IEnumerable<string> ConditionNames(IFilterExpression? filter) =>
        filter?.Root is { } root ? FilterNodeKinds.Conditions(root).Select(condition => condition.PropertyName) : [];

    // Each current field with the output field that feeds it, in field order, judged before any row is laid out so a refusal answers no rows.
    private static IGenericResult<List<(GraphDataSetFieldConfiguration Field, string Feed)>> Feeds(IGraphDataSetConfiguration graph, ILogger logger)
    {
        var feeds = new List<(GraphDataSetFieldConfiguration Field, string Feed)>();
        foreach (var field in graph.GraphFields.Where(candidate => candidate.IsCurrent && !candidate.IsDeleted).OrderBy(candidate => candidate.Ordinal))
        {
            // Why a calculated field is fed by the column of its own name: nothing on a graph read calculates it, so the output either carries it or the read is refused.
            if (field.CalculationName is not null)
            {
                feeds.Add((field, field.Name));
                continue;
            }

            if (field.FedByComponent is not { Length: > 0 } component || field.FedByField is not { Length: > 0 } feed)
                return GenericResult<List<(GraphDataSetFieldConfiguration Field, string Feed)>>.Failure(
                    DataServiceResultCodes.ByName("GraphDataSetFieldOutUnfed"), logger,
                    ResultDetails.Create("field", field.Name, "dataSet", graph.Name));

            if (!string.Equals(component, graph.FieldsOutComponent, StringComparison.OrdinalIgnoreCase))
                return GenericResult<List<(GraphDataSetFieldConfiguration Field, string Feed)>>.Failure(
                    DataServiceResultCodes.ByName("GraphDataSetFieldFedByElsewhere"), logger,
                    ResultDetails.Create("field", field.Name, "dataSet", graph.Name, "fedBy", component).With("fieldsOut", graph.FieldsOutComponent));

            feeds.Add((field, feed));
        }

        return GenericResult<List<(GraphDataSetFieldConfiguration Field, string Feed)>>.Success(feeds);
    }

    private static IGenericResult<List<Dictionary<string, object?>>> Missing(
        IGraphDataSetConfiguration graph, GraphDataSetFieldConfiguration field, string feed, ILogger logger) =>
        GenericResult<List<Dictionary<string, object?>>>.Failure(
            DataServiceResultCodes.ByName("GraphDataSetFedFieldMissing"), logger,
            ResultDetails.Create("field", field.Name, "dataSet", graph.Name, "feedField", feed).With("component", graph.FieldsOutComponent).With("output", graph.FieldsOutOutput));
}
