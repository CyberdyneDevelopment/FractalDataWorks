using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// The page of the data sets a list request's selections keep (FDW-8332), read the way the workspace list reads its page (FDW-8294).
/// </summary>
/// <remarks>
/// <para>
/// The ids are selected first, in one query on the data set domain table that carries the ids, kinds, tags and search the request states and reads no text.
/// When the request asks for a category, the selected data sets are read as a set without their texts, and a data set is kept when its category is under the
/// one asked for: the category sits on the implementation tables, so the query cannot carry it. Only the page of the kept data sets is then composed, with
/// their descriptions when the list shows them.
/// </para>
/// <para>
/// A selected data set with no implementation row has no category to read: it is kept whatever category the request asks for. On the page it fails that page
/// (SERVICES-91006, the member page read), as a broken description of a data set on the page does (Descriptions 91400). A data set off the page is never
/// composed, so it fails nothing, and the total counts it. A data set deleted between the reads is left out of the page and of the total.
/// </para>
/// </remarks>
internal sealed class DataSetListSelection
{
    private readonly IDataSetConfigurationProvider _provider;
    private readonly IDataSetRecordProvider _records;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DataSetListSelection"/> class.</summary>
    /// <param name="provider">Reads the selected data sets' categories and composes the page.</param>
    /// <param name="records">Selects the ids, in one query on the domain table.</param>
    /// <param name="logger">The logger.</param>
    internal DataSetListSelection(IDataSetConfigurationProvider provider, IDataSetRecordProvider records, ILogger? logger = null)
    {
        _provider = provider;
        _records = records;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Reads one page of the data sets the selection and the category keep.</summary>
    /// <param name="selection">The query on the domain table: the ids, kinds, tags and search the request states, every match, in the list's order.</param>
    /// <param name="categoryIds">The category asked for and every category below it; null when the request asks for none.</param>
    /// <param name="skip">How many kept data sets precede the page.</param>
    /// <param name="take">How many the page holds at most.</param>
    /// <param name="options">Whether the page's data sets are read with their descriptions.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The page with how many data sets are kept in all, or the failure of a read or of the page's composition.</returns>
    internal async Task<IGenericResult<ConfigurationPage<IDataSetImplementationConfiguration>>> Page(
        DomainQuery selection, IReadOnlyCollection<Guid>? categoryIds, int skip, int take, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        var kept = await Kept(selection, categoryIds, ct).ConfigureAwait(false);
        if (kept.IsFailure || kept.Value is not { } ids) return kept.ToNewResult<ConfigurationPage<IDataSetImplementationConfiguration>>();

        var window = ids.Skip(skip).Take(take).ToList();
        var shown = await Composed(window, selection.Ordering, options, ct).ConfigureAwait(false);
        if (shown.IsFailure || shown.Value is not { } read) return shown.ToNewResult<ConfigurationPage<IDataSetImplementationConfiguration>>();

        // A data set deleted since it was selected is not in the page's read, and is not counted.
        return GenericResult<ConfigurationPage<IDataSetImplementationConfiguration>>.Success(new ConfigurationPage<IDataSetImplementationConfiguration>(
            skip, take, skip + window.Count < ids.Count, _ => read.ToAsyncEnumerable(), ids.Count - (window.Count - read.Count)));
    }

    // The ids of the selected data sets the category keeps, in the list's order. With no category asked for, every selected one.
    private async Task<IGenericResult<List<Guid>>> Kept(DomainQuery selection, IReadOnlyCollection<Guid>? categoryIds, CancellationToken ct)
    {
        var selected = await Selected(selection, ct).ConfigureAwait(false);
        if (selected.IsFailure || selected.Value is not { } ids) return selected;

        if (categoryIds is null)
        {
            DataSetEndpointLog.DataSetListSelected(_logger, ids.Count, ids.Count);
            return selected;
        }

        var read = await _provider.GetSet(ids, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } dataSets) return read.ToNewResult<List<Guid>>();

        var byId = dataSets.ToDictionary(dataSet => dataSet.Id);
        var unread = ids.Count(id => !byId.ContainsKey(id));
        if (unread > 0) DataSetEndpointLog.DataSetListCategoryUnread(_logger, unread);

        var kept = ids.Where(id => !byId.TryGetValue(id, out var dataSet) || (dataSet.CategoryId is { } cited && categoryIds.Contains(cited))).ToList();
        DataSetEndpointLog.DataSetListSelected(_logger, ids.Count, kept.Count);
        return GenericResult<List<Guid>>.Success(kept);
    }

    // The selected ids, every one in the list's order: one query on the data set domain table, which reads no text and composes nothing. A request
    // cancelled before or while it is read ends with the coded cancelled result (DATASETS-10010), as the list's search did (FDW-6119).
    private async Task<IGenericResult<List<Guid>>> Selected(DomainQuery selection, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
            return GenericResult<List<Guid>>.Failure(DataSetsResultCodes.ListCancelled, _logger, ResultDetails.Create());

        try
        {
            var page = await _records.Get(selection, ct).ConfigureAwait(false);
            if (page.IsFailure || page.Value is not { } rows) return page.ToNewResult<List<Guid>>();

            var ids = new List<Guid>();
            await foreach (var row in rows.Items.WithCancellation(ct).ConfigureAwait(false))
                ids.Add(row.Id);

            return rows.Outcome.IsFailure ? rows.Outcome.ToNewResult<List<Guid>>() : GenericResult<List<Guid>>.Success(ids);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return GenericResult<List<Guid>>.Failure(DataSetsResultCodes.ListCancelled, _logger, ResultDetails.Create());
        }
    }

    // The page's data sets, composed in the list's order: one with no implementation row fails the page (91006), one deleted meanwhile is left out.
    private async Task<IGenericResult<List<IDataSetImplementationConfiguration>>> Composed(
        List<Guid> window, IOrderingExpression? ordering, ConfigurationReadOptions options, CancellationToken ct)
    {
        if (window.Count == 0) return GenericResult<List<IDataSetImplementationConfiguration>>.Success([]);

        var inWindow = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = nameof(DomainConfiguration.Id),
                Operator = FilterOperators.ByName("In"),
                Value = window.Cast<object?>().ToList(),
            },
        };
        var page = await _provider.Get(new DomainQuery(inWindow, ordering, 0, window.Count, false, null), ConfigurationLevels.RecordOnly, options, ct)
            .ConfigureAwait(false);
        if (page.IsFailure || page.Value is not { } shown) return page.ToNewResult<List<IDataSetImplementationConfiguration>>();

        var read = new List<IDataSetImplementationConfiguration>();
        await foreach (var dataSet in shown.Items.WithCancellation(ct).ConfigureAwait(false))
            read.Add(dataSet);

        return shown.Outcome.IsFailure
            ? shown.Outcome.ToNewResult<List<IDataSetImplementationConfiguration>>()
            : GenericResult<List<IDataSetImplementationConfiguration>>.Success(read);
    }
}
