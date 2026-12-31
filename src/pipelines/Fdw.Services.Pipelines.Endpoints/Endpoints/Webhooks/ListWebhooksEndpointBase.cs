using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Fdw.Services.Pipelines.Webhooks;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Lists the webhook triggers, a page at a time (FDW-1884). A row never carries the secret or its hash.</summary>
/// <remarks>
/// A page is one query on the triggers' domain table, which searches and reads each trigger's description with its row, then one read of the records of the
/// page's triggers together (FDW-8145); no trigger is read by itself. A trigger on the page that has no record fails the page.
/// </remarks>
public abstract class ListWebhooksEndpointBase : CrudPageEndpointBase<IWebhookTriggerImplementationConfiguration, WebhookSummaryPayload>
{
    private readonly WebhookTriggerConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="ListWebhooksEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The stored webhook triggers.</param>
    protected ListWebhooksEndpointBase(ILogger<ListWebhooksEndpointBase> logger, WebhookTriggerConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "webhooks";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of webhook triggers in name order. ?q= finds text in the name and the description, as far as the DescriptionSearchReach setting " +
        "reaches; ?match= says how the text is compared; ?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether " +
        "another page follows.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<IWebhookTriggerImplementationConfiguration>>> LoadPage(PaginatedListRequest paging, CancellationToken ct) =>
        _provider.Get(
            new DomainQuery(Search.IdFilter(nameof(DomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ConfigurationLevels.RecordOnly,
            ConfigurationReadOptions.Whole,
            ct);

    /// <inheritdoc />
    protected override ValueTask<bool> Include(IWebhookTriggerImplementationConfiguration item, CancellationToken ct) =>
        ValueTask.FromResult(!string.IsNullOrWhiteSpace(item.Name));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<WebhookSummaryPayload>> ToSummary(IWebhookTriggerImplementationConfiguration item, CancellationToken ct) =>
        Task.FromResult<Result<WebhookSummaryPayload>>(item is WebhookTriggerConfiguration trigger
            ? Result<WebhookSummaryPayload>.Succeeded(WebhookPayloadWriter.Summarize(trigger))
            : Failure.From(WebhookEndpointLog<CrudPageEndpointBase<IWebhookTriggerImplementationConfiguration, WebhookSummaryPayload>>.SavedButUnreadable(Logger, item.Name)));
}
