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
    protected ILogger<DeleteRoleEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="DeleteRoleEndpointBase"/> class.</summary>
    protected DeleteRoleEndpointBase(
        ILogger<DeleteRoleEndpointBase> logger,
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
        AuthorizationEndpointLog<DeleteRoleEndpointBase>.DeletingRole(EndpointLogger, req.Name);

        var existing = await _roleProvider.Get(req.Name, ct).ConfigureAwait(false);

        // A read that FAILED and a role that is genuinely absent are opposite facts; reporting the
        // first as 404 tells an administrator the role is gone when the store could not answer.
        if (!existing.HasSucceeded(out var existingValue))
        {
            AuthorizationEndpointLog<DeleteRoleEndpointBase>.AuthorizationReadFailed(EndpointLogger, req.Name, existing.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existing, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existingValue is null)
        {
            AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleNotFound(EndpointLogger, req.Name);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<DeleteRoleEndpointBase>.DeleteRoleRoleNotFound(EndpointLogger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleResolved(EndpointLogger, req.Name, existingValue.Id);

        // Why before OnDeletingRole and the delete: deleting the administrator role while people hold it in the global tenant
        // would leave the platform with no administrator (FDW-1577).
        var kept = await Resolve<IPlatformAdministratorGuard>().CanDeleteRole(req.Name, ct).ConfigureAwait(false);
        if (kept.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(kept, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (kept.IsFailure)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(kept, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why before anyone is signed out (FDW-8504): the row policy refuses the same write later, and the holders would have been signed out
        // for a delete that never happened. The rule is the one the route that sets a role's permissions asks.
        var owner = RoleChangeScope.Owner(
            existingValue, Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), Resolve<IAuthenticationContextAccessor>().Current?.ActiveTenantId, EndpointLogger,
            () => AuthorizationEndpointLog<DeleteRoleEndpointBase>.DeleteRoleTenantNotRecorded(EndpointLogger, req.Name),
            () => AuthorizationEndpointLog<DeleteRoleEndpointBase>.DeleteRoleSharedRoleRefused(EndpointLogger, req.Name),
            () => AuthorizationEndpointLog<DeleteRoleEndpointBase>.DeleteRoleOtherTenantRoleRefused(EndpointLogger, req.Name));
        if (!owner.HasSucceeded(out _))
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(owner.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why before the delete: deleting the role removes its assignments with it (FDW-5222), so afterwards nothing says who held it, and
        // their sessions, which still carry the role's grants, could not be found to end.
        var holders = await RoleHolderSessions.Holders(_userRoles, existingValue.Id, req.Name, EndpointLogger, ct).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(holders, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why also before the delete (FDW-8504): once the role is gone the request cannot be sent again, so sessions that cannot be ended
        // are found out while nothing has changed.
        var endedBefore = await RoleHolderSessions.End(_revocations, holdersValue!, req.Name, EndpointLogger, ct).ConfigureAwait(false);
        if (!endedBefore.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                endedBefore.Caused(AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleNotDeletedSessionsNotEnded(EndpointLogger, req.Name)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        OnDeletingRole(req.Name, existingValue.Id);

        // The role provider removes the role's assignments and permission grants in the same unit as the role.
        var result = await _roleProvider.Delete(existingValue.Id, ct).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleWriteFailed(EndpointLogger, "delete", req.Name, result.CurrentMessage);
            await AnswerNotDeleted(req.Name, result, ct).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleDeleted(EndpointLogger, req.Name);

        await EndSessionsAndRecord(req.Name, holdersValue!,
            RoleChangeAudit.Describe(existingValue.DisplayName, existingValue.Description), ct).ConfigureAwait(false);
    }

    // The holders' sign-ins were ended before the delete, and the delete failed: the answer says so, and the audit records it, because
    // nothing else shows that people were signed out by a change that did not happen (FDW-8504).
    private async Task AnswerNotDeleted(string roleName, Result failed, CancellationToken ct)
    {
        var audited = await RoleChangeAudit.RecordRole(Resolve<IAdministrativeAudit>(), User, "RoleHoldersSignedOut", roleName, null, null).ConfigureAwait(false);
        Result answer = audited.IsSuccess
            ? failed.Caused(AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleNotDeletedHoldersSignedOut(EndpointLogger, roleName, failed.CurrentMessage))
            : Failure.Combine([failed, audited.Caused(AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleNotDeletedHoldersSignedOutNotAudited(EndpointLogger, roleName, audited.CurrentMessage))]);
        await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).WaitAsync(ct).ConfigureAwait(false);
    }

    // The role's grants are gone, so no holder may keep a token that still carries them (FDW-875): the sessions started while the role was
    // being deleted are ended too, and the delete is recorded. A failure here says the role is deleted (FDW-8504).
    private async Task EndSessionsAndRecord(string roleName, IReadOnlyList<string> holderIds, string before, CancellationToken ct)
    {
        var ended = await RoleHolderSessions.End(_revocations, holderIds, roleName, EndpointLogger, ct).ConfigureAwait(false);

        // Recorded even when they are not ended: the role is gone, and the request cannot be sent again.
        var audited = await RoleChangeAudit.RecordRole(Resolve<IAdministrativeAudit>(), User, "RoleDeleted", roleName,
            before, null).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            Result answer = audited.IsSuccess
                ? ended.Caused(AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleDeletedSessionsNotEnded(EndpointLogger, roleName, ended.CurrentMessage))
                : Failure.Combine([ended, audited.Caused(AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleDeletedSessionsNotEndedNorAudited(EndpointLogger, roleName, audited.CurrentMessage))]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!audited.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                audited.Caused(AuthorizationEndpointLog<DeleteRoleEndpointBase>.RoleDeletedNotAudited(EndpointLogger, roleName, audited.CurrentMessage)),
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
