using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Logging;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base endpoint for finding the containers of one data store across all of its paths, one page at a time (FDW-1194).
/// </summary>
/// <remarks>
/// <c>GET /datastores/{Name}/containers?q=&amp;kind=&amp;pathId=&amp;skip=&amp;take=&amp;total=true</c>. The store's paths and their
/// containers are read once, as records only (their fields are read when a container is opened, FDW-951) and with no
/// description, and the page is cut in memory from that read, so one request replaces a request per path: it is ordered by
/// path name and found by path name, which a query on the containers alone cannot do. <c>q</c> is compared with a
/// container's name, the name of its path and its kind, in the way <c>match</c> says, and looked for in the container's
/// description and the descriptions of its fields and keys by one query on the store's containers that answers their ids
/// only, as far as the <c>DescriptionSearchReach</c> setting reaches (FDW-8144); <c>kind</c> keeps one kind of
/// container (without regard to case); <c>pathId</c> keeps one path's. Items come in path-name, then container-name order.
/// The descriptions of the containers of the page, and of no other, are then read in one set read.
/// <para>
/// A store that does not exist fails as not found, and so does a <c>pathId</c> the store has no path for: a path that was
/// asked for and is not there is never answered as a path with no containers.
/// </para>
/// </remarks>
public abstract class SearchDataStoreContainersEndpointBase : CrudPageEndpointBase<DataStoreContainerListItem, DataStoreContainerListItem>
{
    // How far under the store its read goes: its paths are one level down, their containers two.
    private const int ContainerLevels = 2;

    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly IDataStoreContainerPages _containers;

    /// <summary>Initializes a new instance of the <see cref="SearchDataStoreContainersEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreProvider">Reads the store's paths and their containers.</param>
    /// <param name="containers">Finds the containers a search is answered by through their descriptions, and reads the descriptions of the page's.</param>
    protected SearchDataStoreContainersEndpointBase(
        ILogger<SearchDataStoreContainersEndpointBase> logger, IDataStoreConfigurationProvider dataStoreProvider, IDataStoreContainerPages containers)
        : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
        _containers = containers;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <inheritdoc />
    protected override string Route => $"/{ResourceName}/{{Name}}/containers";

    /// <inheritdoc />
    protected override string EndpointSummary => "Find the containers of a data store";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of the store's containers across its paths, in path-name then container-name order, found by ?q= " +
        "(compared with the container name, its path name and its kind as ?match= says, and looked for in the descriptions of the container, its " +
        "fields and its keys as far as the DescriptionSearchReach setting reaches), ?kind= and ?pathId=. Each container carries its description. " +
        "?total=true adds how many containers were selected in all.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <summary>Gets whether the path is named in the route (<c>{PathId}</c>) and not in the query (<c>?pathId=</c>).</summary>
    protected virtual bool PathInRoute => false;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<DataStoreContainerListItem>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var storeName = HttpContext.Request.RouteValues.TryGetValue("Name", out var named) ? named?.ToString() : null;
        if (string.IsNullOrWhiteSpace(storeName))
            return Failure.From(EndpointLogger<CrudPageEndpointBase<DataStoreContainerListItem, DataStoreContainerListItem>>.PaginationValueInvalid(Logger, "Name", string.Empty, "the name of a data store"));

        var pathId = PathFilter();
        if (!pathId.HasSucceeded(out var pathIdValue))
            return pathId.PassUp<ConfigurationPage<DataStoreContainerListItem>>();

        // The store is read without what its descriptions fill, so no text of a container the page does not show is read.
        var store = await _dataStoreProvider.Get(storeName, ContainerLevels, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue))
            return store.PassUp<ConfigurationPage<DataStoreContainerListItem>>();
        if (storeValue is not { } read)
            return Failure.From(DataStoreItemOwnershipLog<CrudPageEndpointBase<DataStoreContainerListItem, DataStoreContainerListItem>>.StoreNotFound(Logger, storeName));

        if (pathIdValue is { } wanted && read.Paths.All(path => path.Id != wanted))
            return Failure.From(DataStoreEndpointLog<CrudPageEndpointBase<DataStoreContainerListItem, DataStoreContainerListItem>>.PathNotFoundInDataStore(Logger, wanted.ToString(), storeName));

        var selected = await Found(Kept(read.Paths, pathIdValue), ct).ConfigureAwait(false);
        if (!selected.HasSucceeded(out var selectedValue) || selectedValue is not { } found)
            return selected.PassUp<ConfigurationPage<DataStoreContainerListItem>>();

        var page = found.Skip(paging.Skip).Take(paging.Take).ToList();
        var described = await Describe(page, ct).ConfigureAwait(false);
        if (!described.IsSuccess)
            return described.PassUp<ConfigurationPage<DataStoreContainerListItem>>();

        var shown = await Show(read.Id, storeName, page, ct).ConfigureAwait(false);
        if (!shown.IsSuccess)
            return shown.PassUp<ConfigurationPage<DataStoreContainerListItem>>();

        return Result<ConfigurationPage<DataStoreContainerListItem>>.Succeeded(new ConfigurationPage<DataStoreContainerListItem>(
            paging.Skip,
            paging.Take,
            found.Count > paging.Skip + paging.Take,
            _ => page.ToAsyncEnumerable(),
            Search.IncludeTotal ? found.Count : null));
    }

    // The page's owners and what the caller may do about each, asked for the whole page at once.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Show(Guid storeId, string storeName, List<DataStoreContainerListItem> page, CancellationToken ct) =>
        DataStoreItemOwnerReads.Show(
            Resolve<IDataStoreItemOwnership>(),
            [.. page.Select(item => DataStoreItemOwnerReads.Container(storeId, storeName, item.PathId, item.PathName, item.Id, item.Name, item))],
            ct);

    // The containers the search keeps: those it finds by container name, path name or kind, and those a description finds. All of them when there is no text.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<DataStoreContainerListItem>>> Found(List<DataStoreContainerListItem> kept, CancellationToken ct)
    {
        if (Search.Search is not { } search)
            return Result<List<DataStoreContainerListItem>>.Succeeded(kept);

        var described = await _containers.Described([.. kept.Select(item => item.Id)], search, ct).ConfigureAwait(false);
        if (!described.HasSucceeded(out var describedValue) || describedValue is not { } ids)
            return described.PassUp<List<DataStoreContainerListItem>>();

        var byDescription = ids.ToHashSet();
        return Result<List<DataStoreContainerListItem>>.Succeeded([.. kept.Where(item => Search.Selects(item.Name, item.PathName, item.ContainerType) || byDescription.Contains(item.Id))]);
    }

    // Gives each container of the page its description, read once for the page.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Describe(List<DataStoreContainerListItem> page, CancellationToken ct)
    {
        var texts = await _containers.Descriptions([.. page.Select(item => item.Id)], ct).ConfigureAwait(false);
        if (!texts.HasSucceeded(out var textsValue) || textsValue is not { } read)
            return texts.PassUp();

        foreach (var item in page)
        {
            if (read.TryGetValue(item.Id, out var text))
                item.Description = text;
        }

        return Result.Succeeded();
    }

    // The containers of the paths the request keeps, in path-name then container-name order: of the path it names and of the kind it names.
    private List<DataStoreContainerListItem> Kept(IEnumerable<DataPathConfiguration> paths, Guid? pathId)
    {
        var kind = HttpContext.Request.Query.TryGetValue("kind", out var asked) && !string.IsNullOrWhiteSpace(asked.ToString())
            ? asked.ToString()
            : null;

        return paths
            .Where(path => pathId is null || path.Id == pathId)
            .OrderBy(path => path.Name, StringComparer.OrdinalIgnoreCase)
            .SelectMany(path => path.Containers
                .OrderBy(container => container.Name, StringComparer.OrdinalIgnoreCase)
                .Select(container => new DataStoreContainerListItem
                {
                    Id = container.Id,
                    Name = container.Name,
                    ContainerType = container.TypeId,
                    ClassificationId = container.ClassificationId,
                    PathId = path.Id,
                    PathName = path.Name,
                    WriteEndpoint = container.WriteEndpoint,
                    WriteMethod = container.WriteMethod,
                    WriteContentType = container.WriteContentType,
                    HasPagingOverride = !string.IsNullOrWhiteSpace(container.PagingStyle),
                    PagingStyle = container.PagingStyle,
                }))
            .Where(item => kind is null || string.Equals(item.ContainerType, kind, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<DataStoreContainerListItem>> ToSummary(DataStoreContainerListItem item, CancellationToken ct)
        => Task.FromResult(Result<DataStoreContainerListItem>.Succeeded(item));

    // The path the request keeps, from the route or the query; nothing when the request keeps them all.
    [ReturnsResultCodes(21003)]
    private Result<Guid?> PathFilter()
    {
        string? text;
        if (PathInRoute)
            text = HttpContext.Request.RouteValues.TryGetValue("PathId", out var routed) ? routed?.ToString() : null;
        else
            text = HttpContext.Request.Query.TryGetValue("pathId", out var asked) ? asked.ToString() : null;

        if (string.IsNullOrWhiteSpace(text))
            return PathInRoute
                ? Failure.From(EndpointLogger<CrudPageEndpointBase<DataStoreContainerListItem, DataStoreContainerListItem>>.PaginationValueInvalid(Logger, "PathId", string.Empty, "the identifier of a path"))
                : Result<Guid?>.NoValue();

        return Guid.TryParse(text, out var id)
            ? Result<Guid?>.Succeeded(id)
            : Failure.From(EndpointLogger<CrudPageEndpointBase<DataStoreContainerListItem, DataStoreContainerListItem>>.PaginationValueInvalid(Logger, PathInRoute ? "PathId" : "pathId", text, "the identifier of a path"));
    }
}
