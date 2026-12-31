using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tags;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for listing data sets, a page at a time. <c>?category=</c> names a category of the DataSet tree and lists the
/// data sets under it and under every category below it (FDW-1473). <c>?kind=Simple,Variation</c> keeps the kinds named (a variation is a data
/// set of kind Variation, FDW-3638); the two together keep what both say. <c>?tag=</c> keeps the data sets that carry every tag named, with or
/// without the others (FDW-3816). <c>?organizationId=</c> keeps the data sets of one organization and <c>?app=</c> those in one app (FDW-10001); <c>?workspace=</c> keeps those one workspace has a link to (FDW-10412). <c>?description=false</c> leaves out the text of each data set: the summaries carry no description, the page says it left
/// it out (<c>leftOut</c>) and the read does not fetch the texts (FDW-6124); absent, or true, answers the description as before.
/// </summary>
public abstract class ListDataSetsEndpointBase
    : CrudPageEndpointBase<IDataSetImplementationConfiguration, DataSetSummaryResponse>
{
    // The query parameter that says whether the page carries each data set's description; it is also the name of the member the page says it left out.
    private const string DescriptionParameter = "description";

    // A variation is linked to a workspace as a data view.
    private static readonly string[] s_workspaceKinds = ["DataSet", "DataView"];

    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly IDataSetRecordProvider _records;
    private readonly ICategoryConfigurationProvider _categories;
    private readonly IDataSetStatuses _statuses;
    private readonly ITagService? _tags;
    private CategoryTree? _tree;
    private IDataSetStatusView? _statusView;
    private bool _showsDescription = true;

    /// <summary>Initializes a new instance of the <see cref="ListDataSetsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSetProvider">Reads the page of data sets.</param>
    /// <param name="records">Selects the ids the list's ids, kinds, tags and search keep, in one query on the domain table that reads no text (FDW-6119, FDW-8143, FDW-8332).</param>
    /// <param name="categories">Reads the category tree the data sets are organised in.</param>
    /// <param name="statuses">The data set domain's answer to a data set's status (FDW-4488).</param>
    /// <param name="tags">The Tags service that answers <c>?tag=</c>; absent on a host that does not run it, which then refuses a request that sends <c>tag</c>.</param>
    protected ListDataSetsEndpointBase(
        ILogger<ListDataSetsEndpointBase> logger,
        IDataSetConfigurationProvider dataSetProvider,
        IDataSetRecordProvider records,
        ICategoryConfigurationProvider categories,
        IDataSetStatuses statuses,
        ITagService? tags = null)
        : base(logger)
    {
        _records = records;
        _tags = tags;
        _statuses = statuses;
        _dataSetProvider = dataSetProvider;
        _categories = categories;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datasets";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override bool Scoped => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of data sets. ?q= finds text in the name, the display name, the abbreviation, the description and the descriptions of the fields, " +
        "aggregates, joins and samples, as ?match= says and as far as the DescriptionSearchReach setting reaches; ?id= keeps those ids; " +
        "?category= keeps the data sets under a category and the categories below it; ?kind= keeps the data set types named; ?tag= keeps the data sets that carry every tag " +
        "named; ?organizationId= keeps the data sets of one organization; ?app= keeps the data sets in one app, by its name or slug; ?workspace= keeps the data sets and data views in one workspace, by its name; ?description=false leaves out each data set's description text and the read of it, and leftOut says so; " +
        "?total=true adds how many data sets the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<IDataSetImplementationConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var read = ReadOptions();
        if (!read.HasSucceeded(out var readValue) || readValue is not { } options)
        {
            return read.PassUp<ConfigurationPage<IDataSetImplementationConfiguration>>();
        }

        var tree = await DataSetCategoryLinks.Tree(_categories, Logger, ct).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null)
        {
            return tree.PassUp<ConfigurationPage<IDataSetImplementationConfiguration>>();
        }

        _tree = treeValue;

        // What a status is judged by, read once for the whole request by the data set domain, so no data set costs a read of its own (FDW-4488).
        var statuses = await _statuses.Read(ct).ConfigureAwait(false);
        if (!statuses.HasSucceeded(out var statusesValue) || statusesValue is null)
        {
            return statuses.PassUp<ConfigurationPage<IDataSetImplementationConfiguration>>();
        }

        _statusView = statusesValue;
        var selection = await TagSelection.Read(TaggedWith, _tags, "DataSet", Logger, ct).ConfigureAwait(false);
        if (!selection.HasSucceeded(out var selectionValue) || selectionValue is null)
        {
            return selection.PassUp<ConfigurationPage<IDataSetImplementationConfiguration>>();
        }

        var kinds = RequestedDataSetKinds.Of(HttpContext.Request, Logger);
        if (!kinds.HasSucceeded(out var kindsValue) || kindsValue is not { } asked)
        {
            return kinds.PassUp<ConfigurationPage<IDataSetImplementationConfiguration>>();
        }

        return await Listed(paging, treeValue, asked, selectionValue, options, ct).ConfigureAwait(false);
    }

    // With no id, search, category, kind, tag, organization, app or workspace asked for, the provider pages the list itself. Otherwise all but the category narrow one query on
    // the domain table, which reads no text; the category, which sits on the implementation tables, narrows what it selects; only the page shown is composed
    // (FDW-8332), so a data set off the page, damaged or not, is never read with its text.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConfigurationPage<IDataSetImplementationConfiguration>>> Listed(
        PaginatedListRequest paging, CategoryTree tree, IReadOnlyList<string> kinds, TagSelection tagged, ConfigurationReadOptions options, CancellationToken ct)
    {
        var requested = HttpContext.Request.Query["category"].ToString();
        if (!DataSetListSearch.Asks(Search) && string.IsNullOrWhiteSpace(requested) && kinds.Count == 0 && !tagged.Applies && !Scope.Applies)
        {
            return await _dataSetProvider.Get(paging.Skip, paging.Take, ConfigurationLevels.RecordOnly, options, ct).ConfigureAwait(false);
        }

        var categoryIds = CategoryIds(tree, requested);
        if (!categoryIds.HasSucceeded(out var categoryIdsValue))
        {
            return categoryIds.PassUp<ConfigurationPage<IDataSetImplementationConfiguration>>();
        }

        var query = kinds.Count > 0 ? RequestedDataSetKinds.Narrow(DataSetListSearch.Query(Search), kinds) : DataSetListSearch.Query(Search);
        var kept = await Scope.Narrow(
            tagged.Narrow(query.Filter, nameof(DataSetDomainConfiguration.Id)), "DataSet", s_workspaceKinds, HttpContext.RequestServices, ct).ConfigureAwait(false);
        if (!kept.HasSucceeded(out var keptValue))
        {
            return kept.PassUp<ConfigurationPage<IDataSetImplementationConfiguration>>();
        }

        return await new DataSetListSelection(_dataSetProvider, _records, Logger.ForOwner<DataSetListSelection>()).Page(
            new DomainQuery(keptValue, query.Ordering, query.Skip, query.Take, query.IncludeTotal, query.Search),
            categoryIdsValue,
            paging.Skip,
            paging.Take,
            options,
            ct).ConfigureAwait(false);
    }

    // What the request says about the description: shown as before when it says nothing, and left out, with the page saying so, when it says false. A value that is
    // neither true nor false is refused.
    [ReturnsResultCodes(21003, 91010)]
    private Result<ConfigurationReadOptions> ReadOptions()
    {
        var description = QueryFlag.Read(HttpContext, DescriptionParameter, Logger, whenAbsent: true);
        if (!description.HasSucceeded(out var descriptionValue))
        {
            return description.PassUp<ConfigurationReadOptions>();
        }

        _showsDescription = descriptionValue;
        LeftOut = _showsDescription ? null : [DescriptionParameter];
        return Result<ConfigurationReadOptions>.Succeeded(_showsDescription ? ConfigurationReadOptions.Whole : ConfigurationReadOptions.WithoutFilledMembers);
    }

    // The category asked for and every category below it, or nothing when the request names none.
    [ReturnsResultCodes(20016, 91010)]
    private Result<IReadOnlyCollection<Guid>?> CategoryIds(CategoryTree tree, string requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
        {
            return Result<IReadOnlyCollection<Guid>?>.NoValue();
        }

        var category = DataSetCategoryLinks.Resolve(tree, requested, Logger);
        return !category.HasSucceeded(out var categoryValue) || categoryValue is not { } categoryId
            ? category.PassUp<IReadOnlyCollection<Guid>?>()
            : Result<IReadOnlyCollection<Guid>?>.Succeeded(tree.SelfAndDescendants(categoryId));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataSetSummaryResponse>> ToSummary(
        IDataSetImplementationConfiguration item, CancellationToken ct)
    {
        var summary = DataSetQueryHelper.MapToSummary(item);
        if (!_showsDescription)
        {
            summary.Description = null;
        }

        var label = DataSetCategoryLinks.Label(
            _tree ?? throw new InvalidOperationException("The category tree is read before a page is."), item.CategoryId, Logger);
        if (!label.HasSucceeded(out var labelValue) || labelValue is null)
        {
            return label.PassUp<DataSetSummaryResponse>();
        }

        summary.Category = labelValue.Name;
        summary.CategoryPath = labelValue.Path;

        // A variation has no status of its own: the view answers success with none. A Graph data set is followed through the data sets it nests (FDW-5299).
        var status = await (_statusView ?? throw new InvalidOperationException("The statuses are read before a page is.")).StatusOfNested(item, ct).ConfigureAwait(false);
        if (!status.HasSucceeded(out var statusValue))
        {
            return status.PassUp<DataSetSummaryResponse>();
        }

        if (statusValue is { } named)
        {
            summary.Status = named.Name;
        }

        return Result<DataSetSummaryResponse>.Succeeded(summary);
    }
}
