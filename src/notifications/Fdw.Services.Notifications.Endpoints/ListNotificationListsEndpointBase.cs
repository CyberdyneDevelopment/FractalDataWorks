using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Endpoints;

/// <summary>
/// Base endpoint for listing all notification lists (recipient groups).
/// </summary>
public abstract class ListNotificationListsEndpointBase : CrudListEndpointBase<NotificationListSummaryDto>
{
    private readonly INotificationLists _lists;

    /// <summary>Initializes a new instance of the <see cref="ListNotificationListsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="lists">Reads the notification lists from the configuration store.</param>
    protected ListNotificationListsEndpointBase(ILogger<ListNotificationListsEndpointBase> logger, INotificationLists lists) : base(logger)
    {
        _lists = lists;
    }

    /// <inheritdoc />
    protected override string ResourceName => "notifications/lists";

    /// <inheritdoc />
    protected override string EndpointSummary => "List notification lists";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns the notification recipient lists in name order, paged. ?q= finds text in the name and the description, as far as the DescriptionSearchReach " +
        "setting reaches, in the one query that reads the lists; ?match= says how the text is compared; ?id= keeps those ids.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<List<NotificationListSummaryDto>>> LoadItems(CancellationToken ct)
    {
        NotificationEndpointLog<CrudListEndpointBase<NotificationListSummaryDto>>.ListingNotificationLists(Logger);

        return LoadNotificationLists(ct);
    }

    // The lists the store holds; a store that holds none answers none, and one that cannot be read answers its failure.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<NotificationListSummaryDto>>> LoadNotificationLists(CancellationToken ct)
    {
        var lists = await _lists.List(Search.Ids, Search.Search, ct).ConfigureAwait(false);
        return lists.HasSucceeded(out var listsValue) && listsValue is { } found
            ? Result<List<NotificationListSummaryDto>>.Succeeded([.. found])
            : lists.PassUp<List<NotificationListSummaryDto>>();
    }
}
