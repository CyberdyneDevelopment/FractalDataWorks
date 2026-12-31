using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Webhooks;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Fdw.Services.Pipelines.Webhooks;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Makes, changes and reads webhook triggers for the endpoints that serve them (FDW-1884): finds the pipeline, judges the run roles,
/// makes the secret and saves through the domain provider, then reads the trigger back as the API answers it.
/// </summary>
public sealed class WebhookTriggers
{
    private readonly WebhookTriggerConfigurationProvider _provider;
    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly RunRoleAuthority _roles;
    private readonly ILogger<WebhookTriggers> _logger;

    /// <summary>Initializes a new instance of the <see cref="WebhookTriggers"/> class.</summary>
    /// <param name="provider">The stored webhook triggers.</param>
    /// <param name="pipelines">The stored pipelines.</param>
    /// <param name="roles">Judges the run roles a caller names.</param>
    /// <param name="logger">The logger.</param>
    public WebhookTriggers(
        WebhookTriggerConfigurationProvider provider, IPipelineConfigurationProvider pipelines, RunRoleAuthority roles, ILogger<WebhookTriggers> logger)
    {
        _provider = provider;
        _pipelines = pipelines;
        _roles = roles;
        _logger = logger;
    }

    /// <summary>Finds a trigger by name.</summary>
    /// <param name="name">The trigger's name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The trigger as it is stored, or null when nothing has that name; or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WebhookTriggerConfiguration?>> Find(string name, CancellationToken ct)
    {
        var read = await _provider.Get(name, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<WebhookTriggerConfiguration?>();
        }

        if (readValue is null)
        {
            return Result<WebhookTriggerConfiguration?>.NoValue();
        }

        // A typed read: a trigger of another implementation is refused with its own coded message, never read as a webhook.
        return readValue is WebhookTriggerConfiguration trigger
            ? Result<WebhookTriggerConfiguration?>.Succeeded(trigger)
            : Failure.From(WebhookEndpointLog<WebhookTriggers>.NotAWebhookTrigger(_logger, name, readValue.Implementation));
    }

    /// <summary>Finds a trigger by name as the API answers it.</summary>
    /// <param name="name">The trigger's name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The payload, or null when nothing has that name; or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WebhookPayload?>> FindPayload(string name, CancellationToken ct)
    {
        var found = await Find(name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            return found.PassUp<WebhookPayload?>();
        }

        return (foundValue is { } trigger ? WebhookPayloadWriter.Write(trigger) : null) is { } payload
            ? Result<WebhookPayload?>.Succeeded(payload)
            : Result<WebhookPayload?>.NoValue();
    }

    /// <summary>Makes a trigger with a new secret.</summary>
    /// <param name="caller">Who is making it; the run roles must be ones they hold.</param>
    /// <param name="request">The trigger in the request.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The trigger and its secret, which is shown only here; or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WebhookCreatedPayload>> Create(IAuthenticationContext caller, WebhookPayload request, CancellationToken ct)
    {
        var (secret, hash, prefix) = WebhookSecret.Create();
        var saved = await Save(caller, request, Guid.CreateVersion7(), new WebhookSecretHash(hash, prefix, DateTimeOffset.UtcNow), mayCreate: true, ct)
            .ConfigureAwait(false);
        if (!saved.HasSucceeded(out var savedValue) || savedValue is not { } payload)
        {
            return saved.PassUp<WebhookCreatedPayload>();
        }

        WebhookEndpointLog<WebhookTriggers>.Made(_logger, payload.Name, payload.Pipeline, prefix);
        return Result<WebhookCreatedPayload>.Succeeded(new WebhookCreatedPayload
        {
            Name = payload.Name,
            Pipeline = payload.Pipeline,
            Enabled = payload.Enabled,
            Description = payload.Description,
            RunRoles = payload.RunRoles,
            Parameters = payload.Parameters,
            SecretPrefix = payload.SecretPrefix,
            SecretCreatedAt = payload.SecretCreatedAt,
            Secret = secret,
        });
    }

    /// <summary>Replaces a trigger's pipeline, state, description, roles and mappings, keeping its secret.</summary>
    /// <param name="caller">Who is changing it; the run roles must be ones they hold.</param>
    /// <param name="request">The trigger in the request.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The trigger as saved, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WebhookPayload>> Replace(IAuthenticationContext caller, WebhookPayload request, CancellationToken ct)
    {
        var original = await Find(request.Name, ct).ConfigureAwait(false);
        if (!original.HasSucceeded(out var originalValue))
        {
            return original.PassUp<WebhookPayload>();
        }

        if (originalValue is not { } current)
        {
            return WebhookRefusal.Of<WebhookPayload>($"no webhook trigger is named '{request.Name}'", _logger);
        }

        return await Save(caller, request, current.Id, new WebhookSecretHash(current.SecretHash, current.SecretPrefix, current.SecretCreatedAt), mayCreate: false, ct)
            .ConfigureAwait(false);
    }

    /// <summary>Refuses: a new secret is made only for a stated caller (FDW-11056).</summary>
    /// <param name="name">The trigger's name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The refusal. Whoever has the secret starts the pipeline with the trigger's run roles, so there is no caller to judge them against here.</returns>
    [ReturnsResultCodes(101999)]
    public Task<Result<WebhookSecretPayload>> NewSecret(string name, CancellationToken ct) =>
        Task.FromResult<Result<WebhookSecretPayload>>(Failure.From(WebhookEndpointLog<WebhookTriggers>.NewSecretWithoutCaller(_logger, name)));

    /// <summary>Makes a new secret for a trigger. The old one stops working at once.</summary>
    /// <param name="caller">Who is asking; the trigger's run roles must be ones they hold (FDW-11056).</param>
    /// <param name="name">The trigger's name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The new secret, which is shown only here; or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WebhookSecretPayload>> NewSecret(IAuthenticationContext caller, string name, CancellationToken ct)
    {
        var original = await Find(name, ct).ConfigureAwait(false);
        if (!original.HasSucceeded(out var originalValue))
        {
            return original.PassUp<WebhookSecretPayload>();
        }

        if (originalValue is not { } trigger)
        {
            return WebhookRefusal.Of<WebhookSecretPayload>($"no webhook trigger is named '{name}'", _logger);
        }

        var held = await HoldsRunRoles(caller, trigger, ct).ConfigureAwait(false);
        if (!held.IsSuccess)
        {
            return held.PassUp<WebhookSecretPayload>();
        }

        var (secret, hash, prefix) = WebhookSecret.Create();
        trigger.SecretHash = hash;
        trigger.SecretPrefix = prefix;
        trigger.SecretCreatedAt = DateTimeOffset.UtcNow;
        var saved = await _provider
            .Update(trigger, WebhookPayloadReader.DomainName, WebhookPayloadReader.ImplementationName, trigger.Name, ct)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<WebhookSecretPayload>();
        }

        WebhookEndpointLog<WebhookTriggers>.NewSecretMade(_logger, trigger.Name, prefix);
        return Result<WebhookSecretPayload>.Succeeded(new WebhookSecretPayload
        {
            Name = trigger.Name, Secret = secret, SecretPrefix = prefix, SecretCreatedAt = trigger.SecretCreatedAt,
        });
    }

    // Whoever has the secret starts the pipeline with the stored roles, so they are judged as if the caller had stated them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> HoldsRunRoles(IAuthenticationContext caller, WebhookTriggerConfiguration trigger, CancellationToken ct)
    {
        if (RunRoleSelection.Refusal(caller, RunRoleSelection.Chosen(trigger.RunRoleNames)) is { } reason)
        {
            return Failure.From(WebhookEndpointLog<WebhookTriggers>.NewSecretRunRolesNotHeld(_logger, trigger.Name, reason));
        }

        return (await _roles.Authorize(caller, trigger.PipelineName, trigger.RunRoleNames, _logger, ct).ConfigureAwait(false)).WithoutValue();
    }

    // Only a create may make the trigger; a replace of a trigger removed since it was read fails instead of bringing it back.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WebhookPayload>> Save(
        IAuthenticationContext caller, WebhookPayload request, Guid id, WebhookSecretHash secret, bool mayCreate, CancellationToken ct)
    {
        var pipeline = await _pipelines.Get(request.Pipeline, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        // A failed read is passed up with its own code; only a pipeline that is not there is refused as not existing (FDW-8952).
        if (!pipeline.HasSucceeded(out var pipelineValue))
        {
            return pipeline.PassUp<WebhookPayload>();
        }

        if (pipelineValue is not { } found)
        {
            return WebhookRefusal.Of<WebhookPayload>($"the pipeline '{request.Pipeline}' does not exist", _logger);
        }

        var roles = await _roles.Authorize(caller, found.Name, request.RunRoles, _logger, ct).ConfigureAwait(false);
        if (!roles.HasSucceeded(out var rolesValue) || rolesValue is not { } judged)
        {
            return roles.PassUp<WebhookPayload>();
        }

        var trigger = WebhookPayloadReader.Read(request, id, found, judged, secret, _logger);
        if (!trigger.HasSucceeded(out var triggerValue) || triggerValue is not { } checkedTrigger)
        {
            return trigger.PassUp<WebhookPayload>();
        }

        var saved = mayCreate
            ? await _provider
                .Save(checkedTrigger, WebhookPayloadReader.DomainName, WebhookPayloadReader.ImplementationName, checkedTrigger.Name, ct)
                .ConfigureAwait(false)
            : await _provider
                .Update(checkedTrigger, WebhookPayloadReader.DomainName, WebhookPayloadReader.ImplementationName, checkedTrigger.Name, ct)
                .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<WebhookPayload>();
        }

        var back = await FindPayload(checkedTrigger.Name, ct).ConfigureAwait(false);
        if (!back.HasSucceeded(out var backValue))
        {
            return back.PassUp<WebhookPayload>();
        }

        return backValue is { } payload
            ? Result<WebhookPayload>.Succeeded(payload)
            : Failure.From(WebhookEndpointLog<WebhookTriggers>.SavedButUnreadable(_logger, checkedTrigger.Name));
    }
}
