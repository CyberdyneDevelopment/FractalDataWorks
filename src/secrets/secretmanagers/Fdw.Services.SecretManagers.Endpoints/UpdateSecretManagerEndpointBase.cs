using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Web.RestEndpoints.Security;

namespace Fdw.Services.SecretManagers.Endpoints;

/// <summary>
/// Base endpoint for updating an existing secret manager configuration.
/// Route: PATCH /secret-managers/{Name}
/// </summary>
public abstract class UpdateSecretManagerEndpointBase : Endpoint<UpdateSecretManagerRequest, SecretManagerDetailResponse>
{
    private readonly ISecretManagerConfigurationProvider _configProvider;
    private readonly ILogger<UpdateSecretManagerEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateSecretManagerEndpointBase"/> class.
    /// </summary>
    protected UpdateSecretManagerEndpointBase(
        ISecretManagerConfigurationProvider configProvider,
        ILogger<UpdateSecretManagerEndpointBase> logger)
    {
        _configProvider = configProvider;
        _logger = logger ?? NullLogger<UpdateSecretManagerEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Patch("/secret-managers/{Name}");
        // Secret managers are the platform's, owned by the system tenant: only a platform administrator lists, reads
        // or changes one. A tenant never touches a secret manager or a secret; a connection's credentials are set
        // through the connection (FDW-1086).
        Policies(AuthConstants.PlatformAdminPolicy);
        Summary(s =>
        {
            s.Summary = "Update secret manager";
            s.Description = "Changes the settings of an existing secret manager. Send the settings to change as a JSON object under 'configuration'; the members left out keep their values. A setting the secret manager's type does not take is refused, naming it and listing those it takes.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(UpdateSecretManagerRequest req, CancellationToken ct)
    {
        try
        {
            SecretManagerEndpointLog<UpdateSecretManagerEndpointBase>.UpdatingSecretManager(_logger, req.Name);

            // The platform's own managers are rows of the system tenant, which only the system context reads (FDW-9246): a platform administrator reads them in the
            // platform's scope, every other caller in its own session under the tenant row policy (PlatformAdministratorScope, the reservation's own test).
            var accessor = Resolve<IAuthenticationContextAccessor>();
            using var platform = PlatformAdministratorScope.Enter(RouteText, User, Resolve<ISystemRoleConfiguration>(), accessor, _logger);

            var existingResult = await _configProvider.Get(req.Name, ct).ConfigureAwait(false);
            // A read that failed or was cancelled is answered as itself, never as "not found" (FDW-10707).
            if (!existingResult.HasSucceeded(out var existing))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(existingResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (existing == null)
            {
                SecretManagerEndpointLog<UpdateSecretManagerEndpointBase>.SecretManagerNotFound(_logger, req.Name);
                await HttpContext.WriteNotFound("SecretManager", req.Name, ct).ConfigureAwait(false);
                return;
            }

            // The implementation the domain row names is the secret manager's type, and its settings are what this route changes: the sent
            // members are laid over the stored ones and saved. The domain row's Description and Environment are not written by a save of the
            // implementation, so this route does not take them (FDW-2890).
            var changed = SecretManagerSettings.Read(existing.Implementation, req.Configuration, existing, _logger);
            if (!changed.HasSucceeded(out var changedValue) || changedValue is null)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(changed, HttpContext)).ConfigureAwait(false);
                return;
            }

            changedValue.Id = existing.Id;
            var saveResult = await Saved(platform is not null, accessor, existing, changedValue, ct).ConfigureAwait(false);
            if (!saveResult.IsSuccess)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(saveResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            SecretManagerEndpointLog<UpdateSecretManagerEndpointBase>.SecretManagerUpdated(_logger, req.Name);

            var detail = new SecretManagerDetailResponse
            {
                Id = existing.Id,
                Name = existing.Name,
                SecretManagerType = existing.Implementation,
                Implementation = existing.Implementation
            };

            await Send.OkAsync(detail, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            SecretManagerEndpointLog<UpdateSecretManagerEndpointBase>.UnexpectedError(_logger, ex);
            throw;
        }
    }

    private const string RouteText = "PATCH /secret-managers/{Name}";

    // The save of the changed settings. A platform administrator's write runs in the platform's scope for the tenant the manager belongs to, read from its own
    // row, so the new version stays that tenant's (a scope that states no tenant would stamp it for the default tenant, which every tenant reads). Every other
    // caller writes in its own session, where the tenant write rule decides.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Saved(
        bool platformAdministrator, IAuthenticationContextAccessor accessor, ISecretManagerImplementationConfiguration existing,
        ISecretManagerImplementationConfiguration changed, CancellationToken ct)
    {
        if (!platformAdministrator)
            return await _configProvider.Update(changed, "SecretManager", existing.Implementation, existing.Name, ct).ConfigureAwait(false);

        var owner = await Resolve<SecretManagerConfigurationProvider>().TenantOf(existing.Id, ct).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ownerValue))
            return owner.PassUp();

        using (PlatformAdministratorScope.EnterOwnedBy(RouteText, accessor, ownerValue, _logger))
            return await _configProvider.Update(changed, "SecretManager", existing.Implementation, existing.Name, ct).ConfigureAwait(false);
    }
}
