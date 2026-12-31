using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists a workspace's items of one type, whichever package they belong to, one page at a time.</summary>
/// <remarks>One route serves every type, so a package that adds a type adds no route to list it.</remarks>
public abstract class ListWorkspaceItemsEndpointBase : CrudPageEndpointBase<WorkspaceItem, WorkspaceItemDto>
{
    private readonly IWorkspaceItems _items;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceItemsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="items">Lists the items.</param>
    protected ListWorkspaceItemsEndpointBase(ILogger<ListWorkspaceItemsEndpointBase> logger, IWorkspaceItems items) : base(logger)
    {
        _items = items;
    }

    /// <inheritdoc />
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>Which items a caller sees is decided by their role in the workspace, or by what the workspace shows anyone who may open it.</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/items/{ItemType}";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointSummary => "List a workspace's items of one type";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of the workspace's items of the type in name order, sized by ?skip= and ?take=; ?q= keeps the items whose name contains the text.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<WorkspaceItem>>> LoadPage(PaginatedListRequest paging, CancellationToken ct)
    {
        var query = new WorkspaceItemsQuery(FromRoute("ItemType"), Search.Search is { } search ? search.Text : null, paging.Skip, paging.Take);
        var listed = await _items.List(FromRoute("Name"), query, ct).ConfigureAwait(false);
        return !listed.HasSucceeded(out var listedValue) || listedValue is not { } page
            ? listed.PassUp<ConfigurationPage<WorkspaceItem>>()
            : Result<ConfigurationPage<WorkspaceItem>>.Succeeded(
                new ConfigurationPage<WorkspaceItem>(paging.Skip, paging.Take, page.HasMore, _ => page.Items.ToAsyncEnumerable(), null));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<WorkspaceItemDto>> ToSummary(WorkspaceItem item, CancellationToken ct)
        => Task.FromResult<Result<WorkspaceItemDto>>(Result<WorkspaceItemDto>.Succeeded(new WorkspaceItemDto
        {
            Id = item.Id,
            Name = item.Name,
            ItemType = item.ItemType,
            OwnerUserId = item.OwnerUserId,
            ChangedAt = item.ChangedAt,
            MayRead = item.Rights.MayRead,
            MayManage = item.Rights.MayManage,
        }));

    private string FromRoute(string name) => string.Create(CultureInfo.InvariantCulture, $"{HttpContext.GetRouteValue(name)}");
}
