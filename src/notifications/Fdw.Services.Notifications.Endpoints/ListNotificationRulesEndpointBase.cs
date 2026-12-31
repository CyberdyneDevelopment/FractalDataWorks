using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using System;
using Fdw.Web.RestEndpoints.Models;

namespace Fdw.Services.Notifications.Endpoints;

/// <summary>
/// Base endpoint for listing notification rules, one page at a time (FDW-951).
/// </summary>
/// <remarks>
/// A page is one read of the notification rules domain table: the fields a rule's summary shows live on the
/// domain row, so no rule's implementation is read to list it (FDW-1005).
/// </remarks>
public abstract class ListNotificationRulesEndpointBase
    : CrudPageEndpointBase<NotificationRuleDomainConfiguration, NotificationRuleSummaryDto>
{
    private readonly INotificationRuleConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="ListNotificationRulesEndpointBase"/> class.</summary>
    protected ListNotificationRulesEndpointBase(ILogger<ListNotificationRulesEndpointBase> logger, INotificationRuleConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "notifications/rules";

    /// <inheritdoc />
    protected override string EndpointSummary => "List notification rules";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of notification rules in name order. ?q= finds text in the name and the description, as far as the " +
        "DescriptionSearchReach setting reaches; ?match= says how the text is compared; ?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<NotificationRuleDomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        NotificationEndpointLog<CrudPageEndpointBase<NotificationRuleDomainConfiguration, NotificationRuleSummaryDto>>.ListingNotificationRules(Logger);
        return _provider.Get(
            new DomainQuery(
                Search.IdFilter(nameof(NotificationRuleDomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ct);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<NotificationRuleSummaryDto>> ToSummary(NotificationRuleDomainConfiguration item, CancellationToken ct)
        => Task.FromResult(Result<NotificationRuleSummaryDto>.Succeeded(new NotificationRuleSummaryDto
        {
            Id = item.Id,
            Name = item.Name,
            Description = item.Description,
            IsEnabled = item.IsEnabled,
            NotificationServiceType = item.NotificationServiceType,
            NotificationServiceName = item.NotificationServiceName,
            Severity = item.Severity
        }));
}
