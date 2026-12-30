using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists data views, one page at a time (FDW-951).</summary>
/// <remarks>
/// Top-level, not scoped to a workspace: a data view is not owned by exactly one workspace -- see
/// <see cref="CreateDataViewEndpointBase"/> for why. A page is one read of the variation domain table, held to the saved
/// views (<see cref="DataViewScope"/>); nothing is composed. What a view draws (encoding, chart type) and its
/// <c>Filters</c> live on its implementation, and the read of one view (<see cref="GetDataViewEndpointBase"/>) carries them
/// (FDW-1032). The names of the views the page's views are made from are read once for the page, from the data set domain table, which holds no
/// description, so no text of a view the page does not show is read.
/// <para>
/// <c>GET /data-views?q=&amp;match=&amp;id=&amp;skip=&amp;take=&amp;total=true</c>. <c>q</c> is looked for in a view's name, display name and
/// description, as <c>?match=</c> says and as far as the <c>DescriptionSearchReach</c> setting reaches; the view-only scope, the identities and the
/// search are conditions of the page's one query, which reads each view's description with its row (FDW-8144).
/// </para>
/// </remarks>
public abstract class ListDataViewsEndpointBase : CrudPageEndpointBase<DataSetVariationDomainConfiguration, DataViewSummaryResponse>
{
    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly IDataSetRecordProvider _records;

    // The names of the views the page's views are made from, by Id. An endpoint serves one request, so the page that fills this is the page its
    // summaries are written from.
    private Dictionary<Guid, string>? _parentNames;

    /// <summary>Initializes a new instance of the <see cref="ListDataViewsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="variations">Reads the page of data views.</param>
    /// <param name="records">Reads the names of the views the page's views are made from.</param>
    protected ListDataViewsEndpointBase(
        ILogger<ListDataViewsEndpointBase> logger, IDataSetVariationConfigurationProvider variations, IDataSetRecordProvider records) : base(logger)
    {
        _variations = variations;
        _records = records;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "data-views";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of data views in name order. ?q= finds text in the name, the display name and the description, as ?match= says and as far " +
        "as the DescriptionSearchReach setting reaches; ?id= keeps those ids; ?total=true adds how many data views the selections keep in all. " +
        "hasMore says whether another page follows.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<DataSetVariationDomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var page = await _variations.Get(Query(paging), ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read)
            return page;

        var views = await read.Items.ToListAsync(ct).ConfigureAwait(false);
        if (!read.Outcome.IsSuccess)
            return read.Outcome.PassUp<ConfigurationPage<DataSetVariationDomainConfiguration>>();

        var parentIds = views.Select(view => view.ParentVariationId).OfType<Guid>().Distinct().ToList();
        var parents = await _records.Get(parentIds, ct).ConfigureAwait(false);
        if (!parents.HasSucceeded(out var parentsValue) || parentsValue is not { } found)
            return parents.PassUp<ConfigurationPage<DataSetVariationDomainConfiguration>>();

        _parentNames = found.ToDictionary(parent => parent.Id, parent => parent.Name);
        return Result<ConfigurationPage<DataSetVariationDomainConfiguration>>.Succeeded(new ConfigurationPage<DataSetVariationDomainConfiguration>(
            read.Skip, read.Take, read.HasMore, _ => views.ToAsyncEnumerable(), read.Total));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<DataViewSummaryResponse>> ToSummary(DataSetVariationDomainConfiguration item, CancellationToken ct)
    {
        var parents = _parentNames
            ?? throw new InvalidOperationException("A data view summary was written before its page was loaded.");

        if (item.ParentVariationId is not { } parentId)
            return Task.FromResult(Result<DataViewSummaryResponse>.Succeeded(DataViewResponseMapper.ToSummary(item, null)));

        return Task.FromResult(parents.TryGetValue(parentId, out var parentName)
            ? Result<DataViewSummaryResponse>.Succeeded(DataViewResponseMapper.ToSummary(item, parentName))
            : DataSetVariationChain.Invalid<DataViewSummaryResponse>(Logger, item.Name, "its parent view no longer exists"));
    }

    // The page's query: the saved views, narrowed to the identities the request lists and searched for its text.
    private DomainQuery Query(PaginatedListRequest paging)
    {
        var filter = Search.IdFilter(nameof(DataSetVariationDomainConfiguration.Id))?.Root is { } ids
            ? new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [DataViewScope.Condition, ids] } }
            : DataViewScope.Filter;

        return new DomainQuery(filter, null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search);
    }
}
