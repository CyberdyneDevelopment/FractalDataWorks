using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;
using Fdw.Services.Notifications.Abstractions;

namespace Fdw.Services.Notifications.Endpoints;

/// <summary>
/// Base endpoint for listing notification configurations, one page at a time.
/// </summary>
/// <remarks>
/// A page is one read of the notifications domain table: a notification's summary is its id, its name and its
/// implementation, all on the domain row, so no notification is composed to list it (FDW-1005). It streams the
/// page envelope <c>{skip, take, hasMore, items}</c> every domain list uses; it used to load every notification
/// whole and answer an in-memory <c>PaginatedResponse</c> (items and totalCount).
/// </remarks>
public abstract class ListNotificationsEndpointBase : CrudPageEndpointBase<NotificationDomainConfiguration, NotificationSummaryDto>
{
    private readonly IDomainRecordProvider<NotificationDomainConfiguration> _provider;

    /// <summary>Initializes a new instance of the <see cref="ListNotificationsEndpointBase"/> class.</summary>
    protected ListNotificationsEndpointBase(ILogger<ListNotificationsEndpointBase> logger, IDomainRecordProvider<NotificationDomainConfiguration> provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "notifications";

    /// <inheritdoc />
    protected override string EndpointSummary => "List notifications";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of notification configurations in name order. ?q= finds text in the name and the description, as far as the " +
        "DescriptionSearchReach setting reaches; ?match= says how the text is compared; ?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<NotificationDomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        NotificationEndpointLog<CrudPageEndpointBase<NotificationDomainConfiguration, NotificationSummaryDto>>.ListingNotifications(Logger);
        return _provider.Get(
            new DomainQuery(
                Search.IdFilter(nameof(NotificationDomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ct);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<NotificationSummaryDto>> ToSummary(NotificationDomainConfiguration item, CancellationToken ct)
        => Task.FromResult(Result<NotificationSummaryDto>.Succeeded(NotificationMapper.ToSummary(item)));
}
