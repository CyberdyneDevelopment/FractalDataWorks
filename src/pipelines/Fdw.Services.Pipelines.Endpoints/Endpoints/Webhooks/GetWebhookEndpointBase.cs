using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Webhooks;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Reads a webhook trigger by name (FDW-1884). The answer never carries the secret or its hash.</summary>
public abstract class GetWebhookEndpointBase : CrudGetEndpointBase<WebhookNameRequest, WebhookPayload>
{
    private readonly WebhookTriggers _triggers;

    /// <summary>Initializes a new instance of the <see cref="GetWebhookEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The stored webhook triggers.</param>
    /// <param name="pipelines">The stored pipelines.</param>
    /// <param name="grants">Expands the roles a caller names.</param>
    protected GetWebhookEndpointBase(
        ILogger<GetWebhookEndpointBase> logger,
        WebhookTriggerConfigurationProvider provider,
        IPipelineConfigurationProvider pipelines,
        IRoleGrants grants) : base(logger)
    {
        _triggers = new WebhookTriggers(provider, pipelines, new RunRoleAuthority(grants), logger.ForOwner<WebhookTriggers>());
    }

    /// <inheritdoc />
    protected override string ResourceName => "webhooks";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(WebhookNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<WebhookPayload?>> FindByIdentifier(WebhookNameRequest request, CancellationToken ct) =>
        _triggers.FindPayload(request.Name, ct);
}
