using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Cuts the rows a graph produced to the read that asked for them (FDW-5291): the data set's own filter ANDed with the caller's, the caller's
/// ordering, then the caller's page.
/// </summary>
/// <remarks>
/// The graph runs whole and its rows are held, so the shaping is done here on the held rows, in that order: a page is a page of the filtered and
/// ordered set, never of the rows as they arrived. A read that states no ordering, no page and no filter gets every row.
/// A Simple data set whose source does not filter is cut here too, its rows already filtered (FDW-10312).
/// A filter or an ordering that would compare a date that carries a time zone offset with one that carries none fails the read (FDW-10361).
/// </remarks>
internal static class GraphReadShape
{
    [ReturnsResultCodes(21005, 91010)]
    internal static Result<List<Dictionary<string, object?>>> Apply(
        IEnumerable<IDictionary<string, object?>> rows, IFilterExpression? filter, IDataCommand command, ILogger logger)
    {
        var shaped = InMemoryQuery.Shape(
            rows.Select(row => new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase)), filter?.Root, (command as IQueryCommand)?.Ordering, logger);
        if (!shaped.HasSucceeded(out var ordered) || ordered is null || (command as IQueryCommand)?.Paging is not { } paging)
            return shaped;

        var skipped = ordered.Skip(paging.Skip);
        return Result<List<Dictionary<string, object?>>>.Succeeded([.. paging.Take is { } take ? skipped.Take(take) : skipped]);
    }
}
