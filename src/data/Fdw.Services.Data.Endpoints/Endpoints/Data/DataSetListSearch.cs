using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Pagination;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// What <c>GET /datasets</c> asks of the data set domain table (FDW-6119, FDW-8332): one query that keeps the ids the request lists and looks for its text in
/// each data set's name, display name and abbreviation, in its description and in the descriptions of what it contains (FDW-8143). The list narrows the same
/// query to the kinds and tags asked for and reads every match in name order, without text; only the page it shows is then composed.
/// </summary>
internal static class DataSetListSearch
{
    // Every match is read: the category narrows the selected ids after the query, and the list is cut to a page once it has.
    private const int AllRows = int.MaxValue - 1;

    /// <summary>Whether the request asks for ids or searches for a text.</summary>
    /// <param name="search">The request's search.</param>
    internal static bool Asks(ListSearch search) => search.Search is not null || search.Ids.Count > 0;

    /// <summary>The query the request's ids and text state, in name order, every match and no total.</summary>
    /// <param name="search">The request's search.</param>
    internal static DomainQuery Query(ListSearch search) =>
        new(
            search.IdFilter(nameof(DataSetDomainConfiguration.Id)),
            new OrderingExpression
            {
                OrderedFields = [new OrderedField { PropertyName = nameof(DataSetDomainConfiguration.Name), Direction = SortDirections.ByName("Ascending") }],
            },
            0,
            AllRows,
            false,
            search.Search);
}
