using System;
using Fdw.Results;
using System.Threading;
using System.Threading.Tasks;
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
/// Base endpoint for deleting a secret manager configuration.
/// Route: DELETE /secret-managers/{Name}
/// </summary>
public abstract class DeleteSecretManagerEndpointBase : Endpoint<DeleteSecretManagerRequest>
{
    private readonly ISecretManagerConfigurationProvider _configProvider;
    private readonly ILogger<DeleteSecretManagerEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteSecretManagerEndpointBase"/> class.
    /// </summary>
    protected DeleteSecretManagerEndpointBase(
        ISecretManagerConfigurationProvider configProvider,
        ILogger<DeleteSecretManagerEndpointBase> logger)
    {
        _configProvider = configProvider;
        _logger = logger ?? NullLogger<DeleteSecretManagerEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Delete("/secret-managers/{Name}");
        // Secret managers are the platform's, owned by the system tenant: only a platform administrator lists, reads
        // or changes one. A tenant never touches a secret manager or a secret; a connection's credentials are set
        // through the connection (FDW-1086).
        Policies(AuthConstants.PlatformAdminPolicy);
        Summary(s =>
        {
            s.Summary = "Delete secret manager";
            s.Description = "Deletes a secret manager configuration by name.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(DeleteSecretManagerRequest req, CancellationToken ct)
    {
        try
        {
            SecretManagerEndpointLog<DeleteSecretManagerEndpointBase>.DeletingSecretManager(_logger, req.Name);

            // The platform's own managers are rows of the system tenant, which only the system context reads (FDW-9246): a platform administrator reads them in the
            // platform's scope, every other caller in its own session under the tenant row policy (PlatformAdministratorScope, the reservation's own test).
            var accessor = Resolve<IAuthenticationContextAccessor>();
            using var platform = PlatformAdministratorScope.Enter(RouteText, User, Resolve<ISystemRoleConfiguration>(), accessor, _logger);

            var existingResult = await _configProvider.Get(req.Name, ct).ConfigureAwait(false);

            // A read that failed is passed up with its own failure, never answered as "not found" (FDW-7144).
            if (!existingResult.HasSucceeded(out var existingResultValue))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(existingResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            var existing = existingResultValue;
            if (existing == null)
            {
                SecretManagerEndpointLog<DeleteSecretManagerEndpointBase>.SecretManagerNotFound(_logger, req.Name);
                await HttpContext.WriteNotFound("SecretManager", req.Name, ct).ConfigureAwait(false);
                return;
            }

            var deleteResult = await Deleted(platform is not null, accessor, existing.Id, ct).ConfigureAwait(false);
            if (!deleteResult.IsSuccess)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(deleteResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            SecretManagerEndpointLog<DeleteSecretManagerEndpointBase>.SecretManagerDeleted(_logger, req.Name);
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            SecretManagerEndpointLog<DeleteSecretManagerEndpointBase>.UnexpectedError(_logger, ex);
            throw;
        }
    }

    private const string RouteText = "DELETE /secret-managers/{Name}";

    // The delete. A platform administrator's runs in the platform's scope for the tenant the manager belongs to, read from its own row, so the version that marks
    // it deleted stays that tenant's; every other caller deletes in its own session, where the tenant write rule decides.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Deleted(bool platformAdministrator, IAuthenticationContextAccessor accessor, Guid id, CancellationToken ct)
    {
        if (!platformAdministrator)
            return await _configProvider.Delete(id, ct).ConfigureAwait(false);

        var owner = await Resolve<SecretManagerConfigurationProvider>().TenantOf(id, ct).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ownerValue))
            return owner.PassUp();

        using (PlatformAdministratorScope.EnterOwnedBy(RouteText, accessor, ownerValue, _logger))
            return await _configProvider.Delete(id, ct).ConfigureAwait(false);
    }
}
