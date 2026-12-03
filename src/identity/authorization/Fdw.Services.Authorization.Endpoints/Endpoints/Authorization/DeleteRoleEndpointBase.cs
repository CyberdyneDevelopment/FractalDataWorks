using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for deleting a role.
/// </summary>
public abstract class DeleteRoleEndpointBase : Endpoint<GetRoleRequest>
{
    /// <summary>Initializes a new instance of the <see cref="DeleteRoleEndpointBase"/> class.</summary>
        private readonly IRoleConfigurationProvider _roleProvider;
    private readonly IUserRoleConfigurationProvider _userRoles;
    private readonly ITokenRevocationStore _revocations;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="DeleteRoleEndpointBase"/> class.</summary>
    protected DeleteRoleEndpointBase(
        ILogger logger,
        IRoleConfigurationProvider roleProvider,
        IUserRoleConfigurationProvider userRoles,
        ITokenRevocationStore revocations)
    {
        EndpointLogger = logger;
        _roleProvider = roleProvider;
        _userRoles = userRoles;
        _revocations = revocations;
    }


    /// <summary>
    /// Gets the role configuration provider.
    /// </summary>
    protected IRoleConfigurationProvider RoleProvider => _roleProvider;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "settings/role:delete".
    /// </summary>
    protected virtual string DeletePolicy => "settings/role:delete";

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/roles/{Name}");
        Policies(DeletePolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(GetRoleRequest req, CancellationToken ct)
    {
        AuthorizationEndpointLog.DeletingRole(EndpointLogger, req.Name);

        var existing = await _roleProvider.Get(req.Name, ct).ConfigureAwait(false);

        // A read that FAILED and a role that is genuinely absent are opposite facts; reporting the
        // first as 404 tells an administrator the role is gone when the store could not answer.
        if (!existing.IsSuccess)
        {
            AuthorizationEndpointLog.AuthorizationReadFailed(EndpointLogger, req.Name, existing.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existing, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existing.Value is null)
        {
            AuthorizationEndpointLog.RoleNotFound(EndpointLogger, req.Name);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(AuthorizationEndpointLog.DeleteRoleRoleNotFound(EndpointLogger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog.RoleResolved(EndpointLogger, req.Name, existing.Value.Id);

        // Why before OnDeletingRole and the delete: deleting the administrator role while people hold it in the global tenant
        // would leave the platform with no administrator (FDW-1577).
        var kept = await Resolve<IPlatformAdministratorGuard>().CanDeleteRole(req.Name, ct).ConfigureAwait(false);
        if (kept.IsFailure)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(kept, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why before anyone is signed out (FDW-8504): the row policy refuses the same write later, and the holders would have been signed out
        // for a delete that never happened. The rule is the one the route that sets a role's permissions asks.
        var owner = RoleChangeScope.Owner(
            existing.Value, Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), Resolve<IAuthenticationContextAccessor>().Current?.ActiveTenantId, EndpointLogger,
            () => AuthorizationEndpointLog.DeleteRoleTenantNotRecorded(EndpointLogger, req.Name),
            () => AuthorizationEndpointLog.DeleteRoleSharedRoleRefused(EndpointLogger, req.Name),
            () => AuthorizationEndpointLog.DeleteRoleOtherTenantRoleRefused(EndpointLogger, req.Name));
        if (owner.IsFailure)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(owner, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why before the delete: deleting the role removes its assignments with it (FDW-5222), so afterwards nothing says who held it, and
        // their sessions, which still carry the role's grants, could not be found to end.
        var holders = await RoleHolderSessions.Holders(_userRoles, existing.Value.Id, req.Name, EndpointLogger, ct).ConfigureAwait(false);
        if (holders.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(holders, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why also before the delete (FDW-8504): once the role is gone the request cannot be sent again, so sessions that cannot be ended
        // are found out while nothing has changed.
        var endedBefore = await RoleHolderSessions.End(_revocations, holders.Value!, req.Name, EndpointLogger, ct).ConfigureAwait(false);
        if (endedBefore.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                GenericResult.Caused(endedBefore, AuthorizationEndpointLog.RoleNotDeletedSessionsNotEnded(EndpointLogger, req.Name)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        OnDeletingRole(req.Name, existing.Value.Id);

        // The role provider removes the role's assignments and permission grants in the same unit as the role.
        var result = await _roleProvider.Delete(existing.Value.Id, ct).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AuthorizationEndpointLog.RoleWriteFailed(EndpointLogger, "delete", req.Name, result.CurrentMessage);
            await AnswerNotDeleted(req.Name, result, ct).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog.RoleDeleted(EndpointLogger, req.Name);

        await EndSessionsAndRecord(req.Name, holders.Value!,
            RoleChangeAudit.Describe(existing.Value.DisplayName, existing.Value.Description), ct).ConfigureAwait(false);
    }

    // The holders' sign-ins were ended before the delete, and the delete failed: the answer says so, and the audit records it, because
    // nothing else shows that people were signed out by a change that did not happen (FDW-8504).
    private async Task AnswerNotDeleted(string roleName, IGenericResult failed, CancellationToken ct)
    {
        var audited = await RoleChangeAudit.RecordRole(Resolve<IAdministrativeAudit>(), User, "RoleHoldersSignedOut", roleName, null, null, ct).ConfigureAwait(false);
        await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Caused(failed, audited.IsFailure
            ? AuthorizationEndpointLog.RoleNotDeletedHoldersSignedOutNotAudited(EndpointLogger, roleName, audited.CurrentMessage)
            : AuthorizationEndpointLog.RoleNotDeletedHoldersSignedOut(EndpointLogger, roleName, failed.CurrentMessage)), HttpContext)).ConfigureAwait(false);
    }

    // The role's grants are gone, so no holder may keep a token that still carries them (FDW-875): the sessions started while the role was
    // being deleted are ended too, and the delete is recorded. A failure here says the role is deleted (FDW-8504).
    private async Task EndSessionsAndRecord(string roleName, IReadOnlyList<string> holderIds, string before, CancellationToken ct)
    {
        var ended = await RoleHolderSessions.End(_revocations, holderIds, roleName, EndpointLogger, ct).ConfigureAwait(false);

        // Recorded even when they are not ended: the role is gone, and the request cannot be sent again.
        var audited = await RoleChangeAudit.RecordRole(Resolve<IAdministrativeAudit>(), User, "RoleDeleted", roleName,
            before, null, ct).ConfigureAwait(false);
        if (ended.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Caused(ended, audited.IsFailure
                ? AuthorizationEndpointLog.RoleDeletedSessionsNotEndedNorAudited(EndpointLogger, roleName, audited.CurrentMessage)
                : AuthorizationEndpointLog.RoleDeletedSessionsNotEnded(EndpointLogger, roleName, ended.CurrentMessage)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (audited.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                GenericResult.Caused(audited, AuthorizationEndpointLog.RoleDeletedNotAudited(EndpointLogger, roleName, audited.CurrentMessage)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        OnRoleDeleted(roleName);

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Called when deleting a role. Override for custom logging.
    /// </summary>
    protected virtual void OnDeletingRole(string roleName, Guid roleId)
    {
    }

    /// <summary>
    /// Called when a role has been deleted. Override for custom logging.
    /// </summary>
    protected virtual void OnRoleDeleted(string roleName)
    {
    }
}
