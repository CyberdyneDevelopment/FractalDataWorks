using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Tags;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base endpoint for listing configured data stores, one page at a time.
/// </summary>
/// <remarks>
/// A page is one read of the data stores domain table: the fields a list shows live on the domain row, so no
/// store's implementation, paths, containers or fields are read to list it (FDW-1003). The connections the
/// page's stores name are read once for the whole page, from the connection domain's own provider.
/// <para>
/// <c>GET /datastores?q=&amp;match=&amp;id=&amp;tag=&amp;skip=&amp;take=&amp;total=true</c>. Which stores the list shows, the identities and tags the
/// request names and the search are conditions of the page's one query, so a page is full and a total counts only what the list shows (FDW-8144).
/// <c>q</c> is looked for in a store's name, its description and the descriptions of its paths, containers, fields and keys, as <c>?match=</c> says and
/// as far as the <c>DescriptionSearchReach</c> setting reaches; each store's own description is read with its row.
/// </para>
/// <para>
/// A store the host declares in configurationSchema.json is the platform's own and is never listed: the request-facing
/// data gateway refuses requests over it (FDW-1068), so a row that bears its name could only mislead. Which stores those
/// are is read off the stores the configuration gateway built (<c>IDataStore.DeclaredByHost</c>), not from a list of names.
/// A row with no name or no implementation, or one that states the domain as its implementation, is not listed either. The configuration store
/// compares those texts as it compares any other.
/// </para>
/// </remarks>
public abstract class ListDataStoresEndpointBase
    : CrudPageEndpointBase<DataStoreDomainConfiguration, DataStoreSummaryResponse>
{
    // The implementation a row states when it states the domain itself, which no list shows.
    private const string DomainImplementation = "DataStore";

    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly ConnectionNames _connectionNames;
    private readonly IConfigurationGatewayProvider _configurationGateways;
    private readonly ITagService? _tags;

    // What this request's page found for the connections it names. An endpoint serves one request, so the
    // page that fills this is the page its summaries are written from.
    private ConnectionNameLookup? _connectionNameLookup;

    /// <summary>Initializes a new instance of the <see cref="ListDataStoresEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreProvider">Reads the page of data stores.</param>
    /// <param name="connectionProvider">Reads the connections the page's stores name, for their names.</param>
    /// <param name="authorization">Asks whether the caller may read connections, before the summary names one.</param>
    /// <param name="configurationGateways">Holds the stores the host declared, which are never listed.</param>
    /// <param name="tags">The Tags service that answers <c>?tag=</c>; absent on a host that does not run it, which then refuses a request that sends <c>tag</c> (FDW-3816).</param>
    protected ListDataStoresEndpointBase(
        ILogger<ListDataStoresEndpointBase> logger,
        IDataStoreConfigurationProvider dataStoreProvider,
        ConnectionConfigurationProvider connectionProvider,
        IAuthorizationService authorization,
        IConfigurationGatewayProvider configurationGateways,
        ITagService? tags = null) : base(logger)
    {
        _tags = tags;
        _dataStoreProvider = dataStoreProvider;
        _configurationGateways = configurationGateways;
        _connectionNames = new ConnectionNames(connectionProvider, authorization, logger);
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of data stores in name order. ?q= finds text in the name, the description and the descriptions of the paths, containers, " +
        "fields and keys, as ?match= says and as far as the DescriptionSearchReach setting reaches; ?id= keeps those ids; ?tag= keeps the data stores " +
        "that carry every tag named; ?total=true adds how many data stores the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override async Task<IGenericResult<ConfigurationPage<DataStoreDomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var selection = await TagSelection.Read(TaggedWith, _tags, "DataStore", Logger, ct).ConfigureAwait(false);
        if (selection.IsFailure || selection.Value is null)
            return selection.ToNewResult<ConfigurationPage<DataStoreDomainConfiguration>>();

        var hostDeclared = HostDeclaredDataStores.Names(_configurationGateways);
        if (hostDeclared.IsFailure || hostDeclared.Value is null)
            return hostDeclared.ToNewResult<ConfigurationPage<DataStoreDomainConfiguration>>();

        var page = await _dataStoreProvider.Get(Query(paging, selection.Value, hostDeclared.Value), ct).ConfigureAwait(false);
        if (!page.IsSuccess)
            return page;

        // The rows are already read; a page is at most one page of them. Their connections are named in one query.
        var stores = await page.Value!.Items.ToListAsync(ct).ConfigureAwait(false);
        if (page.Value.Outcome.IsFailure)
            return page.Value.Outcome.ToNewResult<ConfigurationPage<DataStoreDomainConfiguration>>();

        var names = await _connectionNames.Read(
            stores.Select(store => store.ConnectionId).OfType<Guid>().ToList(), HttpContext.User, ct).ConfigureAwait(false);
        if (!names.IsSuccess)
            return names.ToNewResult<ConfigurationPage<DataStoreDomainConfiguration>>();

        _connectionNameLookup = names.Value;

        return GenericResult<ConfigurationPage<DataStoreDomainConfiguration>>.Success(new ConfigurationPage<DataStoreDomainConfiguration>(
            page.Value.Skip, page.Value.Take, page.Value.HasMore, _ => stores.ToAsyncEnumerable(), page.Value.Total));
    }

    // The page's query: the stores the list shows, narrowed to the identities and tags the request names (FDW-3816) and searched for its text. A page
    // narrowed by tags carries its total whether or not the request asked for one.
    private DomainQuery Query(PaginatedListRequest paging, TagSelection selection, HashSet<string> hostDeclared)
    {
        List<IFilterNode> kept =
        [
            NoneOf(nameof(DataStoreDomainConfiguration.Name), [string.Empty, .. hostDeclared]),
            NoneOf(nameof(DataStoreDomainConfiguration.Implementation), [string.Empty, DomainImplementation]),
        ];
        if (Search.IdFilter(nameof(DataStoreDomainConfiguration.Id))?.Root is { } ids)
            kept.Add(ids);

        return new DomainQuery(
            selection.Narrow(
                new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = kept } }, nameof(DataStoreDomainConfiguration.Id)),
            null,
            paging.Skip,
            paging.Take,
            Search.IncludeTotal || selection.Applies,
            Search.Search);
    }

    private static FilterCondition NoneOf(string property, List<object?> values) =>
        new() { PropertyName = property, Operator = FilterOperators.ByName("NotIn"), Value = values };

    /// <summary>Maps a data store to its summary, naming the connection it is reached through.</summary>
    /// <param name="item">The store, as the data stores domain table holds it.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The summary.</returns>
    /// <remarks>
    /// Connections are for administrators to see: the name is there only when the caller may read connections
    /// and the row is visible to them, and is left out otherwise. A connection that could not be READ failed
    /// the page before it started (see <see cref="LoadPage"/>) rather than listing a store with an empty name.
    /// </remarks>
    protected override Task<IGenericResult<DataStoreSummaryResponse>> ToSummary(DataStoreDomainConfiguration item, CancellationToken ct)
    {
        var names = _connectionNameLookup
            ?? throw new InvalidOperationException("A data store summary was written before its page was loaded.");

        return Task.FromResult(GenericResult<DataStoreSummaryResponse>.Success(new DataStoreSummaryResponse
        {
            Id = item.Id,
            Name = item.Name,
            StoreType = item.Implementation,
            ConnectionId = item.ConnectionId,
            ConnectionName = names.Of(item.ConnectionId, item.Name),
            IsAbstract = DataStoreTypes.ByName(item.Implementation).IsAbstract,
            Description = item.Description,
            ClassificationId = item.ClassificationId,
            ShowInLineage = item.ShowInLineage,
            LastDiscoveredAt = item.LastDiscoveredAt,
            CreatedAt = item.CreatedAt,
        }));
    }
}
