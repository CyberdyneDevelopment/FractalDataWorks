using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Rights;

namespace Fdw.Services.Pipelines.Webhooks;

/// <summary>The webhook triggers that carry run roles (FDW-11040).</summary>
public sealed class WebhookRunRightsHolders : IRunRightsHolders
{
    private const string Domain = "WebhookTrigger";
    private const string Implementation = "Webhook";

    private readonly WebhookTriggerConfigurationProvider _webhooks;
    private readonly IAuthenticationContextAccessor _authentication;

    /// <summary>Initializes a new instance of the <see cref="WebhookRunRightsHolders"/> class.</summary>
    /// <param name="webhooks">Reads the webhook triggers.</param>
    /// <param name="authentication">The caller.</param>
    public WebhookRunRightsHolders(WebhookTriggerConfigurationProvider webhooks, IAuthenticationContextAccessor authentication)
    {
        _webhooks = webhooks;
        _authentication = authentication;
    }

    /// <inheritdoc />
    public string Kind => RunRightsHolderKinds.Webhook;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<RunRightsHolder>>> Holders(CancellationToken cancellationToken = default)
    {
        // Read as the system: a holder of another tenant counts too. Read from the store: one that another host just made counts too.
        using (UncachedConfigurationReads.Begin())
        using (new SystemAuthenticationContextScope(_authentication))
        {
            // Without filled members: no description is used, and a system context has no language of its own to read one in.
            var read = await _webhooks.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (read.IsNone) return Result<IReadOnlyList<RunRightsHolder>>.Succeeded([]);
            return read.HasSucceeded(out var webhooks) && webhooks is not null
                ? Result<IReadOnlyList<RunRightsHolder>>.Succeeded([.. webhooks.OfType<WebhookTriggerConfiguration>()
                    .Where(webhook => webhook.RunRoles.Count > 0)
                    .Select(webhook => new RunRightsHolder(Kind, webhook.Id, webhook.TenantId, webhook.Name, webhook.PipelineId, null, webhook.RunRoleNames))])
                : read.PassUp<IReadOnlyList<RunRightsHolder>>();
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveRights(RunRightsHolder holder, CancellationToken cancellationToken = default)
    {
        using var scope = holder.TenantId is { } tenantId
            ? new SystemAuthenticationContextScope(_authentication, tenantId)
            : new SystemAuthenticationContextScope(_authentication);

        var read = await _webhooks.Get(holder.Id, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var stored) || stored is null) return read.PassUp();

        var webhook = (WebhookTriggerConfiguration)stored;

        webhook.ReplaceRunRoles([]);
        webhook.IsEnabled = false;
        return await _webhooks.Update(webhook, Domain, Implementation, webhook.Name, cancellationToken).ConfigureAwait(false);
    }
}
