using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authorization.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for updating a role.
/// </summary>
public abstract class UpdateRoleEndpointBase : Endpoint<UpdateRoleRequest>
{
    // The domain and implementation a role row is written under. These are values the seed already
    // writes (authz.Role Domain/Implementation = 'Role'), not names this endpoint gets to choose:
    // a save under any other pair produces a row nothing composes on the next read.
    private const string RoleDomain = "Role";
    private const string RoleImplementation = "Role";

    /// <summary>Initializes a new instance of the <see cref="UpdateRoleEndpointBase"/> class.</summary>
        private readonly IRoleConfigurationProvider _roleProvider;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<UpdateRoleEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="UpdateRoleEndpointBase"/> class.</summary>
    protected UpdateRoleEndpointBase(ILogger<UpdateRoleEndpointBase> logger, IRoleConfigurationProvider roleProvider)
    {
        EndpointLogger = logger;
        _roleProvider = roleProvider;
    }


    /// <summary>
    /// Gets the role configuration provider.
    /// </summary>
    protected IRoleConfigurationProvider RoleProvider => _roleProvider;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "settings/role:write".
    /// </summary>
    protected virtual string WritePolicy => "settings/role:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/roles/{Name}");
        Policies(WritePolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(UpdateRoleRequest req, CancellationToken ct)
    {
        AuthorizationEndpointLog<UpdateRoleEndpointBase>.UpdatingRole(EndpointLogger, req.Name);

        var existing = await _roleProvider.Get(req.Name, ct).ConfigureAwait(false);

        // A failed read is not an absent role -- 404 here would tell the caller the role is gone.
        if (!existing.HasSucceeded(out var existingValue))
        {
            AuthorizationEndpointLog<UpdateRoleEndpointBase>.AuthorizationReadFailed(EndpointLogger, req.Name, existing.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existing, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existingValue is null)
        {
            AuthorizationEndpointLog<UpdateRoleEndpointBase>.RoleNotFound(EndpointLogger, req.Name);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<UpdateRoleEndpointBase>.UpdateRoleRoleNotFound(EndpointLogger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog<UpdateRoleEndpointBase>.RoleResolved(EndpointLogger, req.Name, existingValue.Id);

        // Taken before ApplyUpdates: it changes the instance it is given, so the "before" would otherwise read as the "after".
        var before = RoleChangeAudit.Describe(existingValue.DisplayName, existingValue.Description);

        var updated = ApplyUpdates(existingValue, req);

        var result = await _roleProvider.Update(updated, RoleDomain, RoleImplementation, updated.Name, ct).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AuthorizationEndpointLog<UpdateRoleEndpointBase>.RoleWriteFailed(EndpointLogger, "update", req.Name, result.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        var audited = await RoleChangeAudit.RecordRole(Resolve<IAdministrativeAudit>(), User, "RoleUpdated", req.Name,
            before, RoleChangeAudit.Describe(updated.DisplayName, updated.Description)).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            AuthorizationEndpointLog<UpdateRoleEndpointBase>.RoleDefinitionNotAudited(EndpointLogger, "RoleUpdated", req.Name, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog<UpdateRoleEndpointBase>.RoleUpdated(EndpointLogger, req.Name);

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Applies updates from the request to the existing configuration.
    /// Override to customize update logic.
    /// </summary>
    protected virtual IRoleImplementationConfiguration ApplyUpdates(IRoleImplementationConfiguration existing, UpdateRoleRequest request)
    {
        if (request.DisplayName is not null)
        {
            existing.DisplayName = request.DisplayName;
        }

        if (request.Description is not null)
        {
            existing.Description = request.Description;
        }

        return existing;
    }
}
