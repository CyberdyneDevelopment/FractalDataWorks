using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Services.Users.Clients.Models;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for revoking a role from a user.
/// The role revocation executes in a transaction for atomicity.
/// </summary>
/// <remarks>
/// The revoke also ends the user's sign-ins, also when the user does not hold the role: a revoke whose sign-ins could not be ended has
/// removed the assignment already, and the same request sent again must still end them (FDW-8504). A failure after the assignment is
/// removed answers what failed, saying that the removal is stored and whether sending the request again helps.
/// </remarks>
public abstract class RevokeUserRoleEndpointBase : Endpoint<RevokeRoleRequest, UserRolesResponse>
{
    /// <summary>Initializes a new instance of the <see cref="RevokeUserRoleEndpointBase"/> class.</summary>
        private readonly IRoleConfigurationProvider _roleProvider;
    private readonly IUserRoleConfigurationProvider _userRoleProvider;

    private readonly IUserConfigurationProvider _userProvider;
    private readonly ITokenRevocationStore _revocations;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<RevokeUserRoleEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="RevokeUserRoleEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="roleProvider">Resolves the role by name.</param>
    /// <param name="userRoleProvider">Reads and deletes the user's role assignments.</param>
    /// <param name="userProvider">Resolves the user by id or name.</param>
    /// <param name="revocations">
    /// Ends the user's live sessions once the role is gone: their tokens carry the role's permissions
    /// until they expire, so removing the assignment alone would not take effect until then.
    /// </param>
    protected RevokeUserRoleEndpointBase(ILogger<RevokeUserRoleEndpointBase> logger, IRoleConfigurationProvider roleProvider,
        IUserRoleConfigurationProvider userRoleProvider,
        IUserConfigurationProvider userProvider,
        ITokenRevocationStore revocations)
    {
        EndpointLogger = logger;
        _roleProvider = roleProvider;
        _userRoleProvider = userRoleProvider;
        _userProvider = userProvider;
        _revocations = revocations;
    }


    /// <summary>
    /// Gets the user-role configuration provider.
    /// </summary>
    protected IUserRoleConfigurationProvider UserRoleProvider => _userRoleProvider;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "users:write".
    /// </summary>
    protected virtual string WritePolicy => "users:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/users/{IdOrName}/roles/{RoleName}");
        Policies(WritePolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(RevokeRoleRequest req, CancellationToken ct)
    {
        
        // The route takes an id OR a name; the domain provider answers each by its own overload.
        var userResult = Guid.TryParse(req.IdOrName, out var parsedUserId)
            ? await _userProvider.Get(parsedUserId, ct).ConfigureAwait(false)
            : await _userProvider.Get(req.IdOrName, ct).ConfigureAwait(false);
        if (!userResult.HasSucceeded(out var user))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (user is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RevokeUserRoleUserNotFound(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var userId = user.Id;
        var userIdString = userId.ToString();

        // A role is held per tenant (FDW-825); revoking acts in the tenant the caller is acting in, and
        // leaves the same role held in any other tenant untouched.
        if (!Guid.TryParse(User.FindFirst(ClaimDefinitions.tenantId.Name)?.Value, out var tenantId))
        {
            AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RoleChangeWithoutTenant(EndpointLogger, userIdString);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RevokeUserRoleForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RevokingUserRole(EndpointLogger, req.RoleName, userIdString);

        try
        {
            await RevokeRole(req.RoleName, userId, tenantId, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.OperationFailed(EndpointLogger, ex, "revoke role", userIdString);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RevokeUserRoleFaulted(EndpointLogger)), HttpContext)).ConfigureAwait(false);
        }
    }

    // Resolves the role, checks the caller may take it away and that the user holds it in the tenant, and that
    // removing it leaves a platform administrator, then removes it.
    private async Task RevokeRole(string roleName, Guid userId, Guid tenantId, CancellationToken ct)
    {
        var roleResult = await _roleProvider.Get(roleName, ct).ConfigureAwait(false);
        if (!roleResult.HasSucceeded(out var roleResultValue))
        {
            AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.AuthorizationReadFailed(EndpointLogger, roleName,
                roleResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(roleResult, HttpContext)).ConfigureAwait(false);
            return;
        }
        if (roleResultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RevokeUserRoleRoleNotFound(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }
        var role = roleResultValue;

        // Why the same rule as giving: taking Admin from an administrator is as strong as giving it, so a caller
        // may take away only a role whose rights they hold themselves (FDW-1577).
        var allowed = await Resolve<IGrantRule>().CanGive([role.Name], tenantId, ct).ConfigureAwait(false);
        if (allowed.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(allowed, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (allowed.IsFailure)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(allowed, HttpContext)).ConfigureAwait(false);
            return;
        }

        var userRolesResult = await _userRoleProvider
            .Find<UserRoleImplementationConfiguration>(
                // authz.UserRoleConfiguration.UserId is a Guid stored as VARCHAR, so comparing
                // the TEXT makes the match depend on how each side happened to spell it. Both
                // sides are parsed and compared as the Guids they are (FDW-532).
                ur => Guid.TryParse(ur.UserId, out var assigned) && assigned == userId, ct)
            .ConfigureAwait(false);
        if (!userRolesResult.HasSucceeded(out var userRoles))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userRolesResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (userRoles is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RevokeUserRoleUserRolesReturnedNothing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var existing = userRoles.FirstOrDefault(ur => ur.RoleId == role.Id && ur.TenantId == tenantId);

        if (existing is null)
        {
            await EndAbsent(role.Name, userId, ct).ConfigureAwait(false);
            return;
        }

        var kept = await Resolve<IPlatformAdministratorGuard>().CanRemove(userId, role.Name, tenantId, ct).ConfigureAwait(false);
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

        await Remove(existing.Id, roleName, role.Name, userId, ct).ConfigureAwait(false);
    }

    // A revoke of a role the user does not hold ends the user's sessions, so that a revoke sent again does what the first could not. No role
    // changed, so the entry is the sign-out itself.
    private async Task EndAbsent(string roleName, Guid userId, CancellationToken ct)
    {
        var userIdString = userId.ToString();
        AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.AbsentRoleEndingSessions(EndpointLogger, roleName, userIdString);

        var ended = await _revocations.RevokeAll(userId, DateTimeOffset.UtcNow, ct).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                ended.Caused(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.AbsentRoleSessionsNotEnded(EndpointLogger, roleName, userIdString)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        // The sign-ins were ended for a person, by a caller, with no role change to say so: recorded as what it is (FDW-8504).
        var audited = await RoleChangeAudit.RecordUserRole(Resolve<IAdministrativeAudit>(), User, "UserSignInsEnded", userId,
            roleName, null, null).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                audited.Caused(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.AbsentRoleSessionsEndedNotAudited(EndpointLogger, roleName, userIdString, audited.CurrentMessage)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    // Deletes the assignment, ends the user's live sessions, and records the revocation in the audit trail.
    private async Task Remove(Guid assignmentId, string requestedRoleName, string roleName, Guid userId, CancellationToken ct)
    {
        var userIdString = userId.ToString();

        // Not atomic. Delete is two writes -- the implementation row then the domain row -- and
        // nothing rolls the first back if the second fails. Deferred deliberately: this endpoint
        // inherits atomicity the moment the provider's Delete gets it, with no change here.
        var revokeResult = await _userRoleProvider.Delete(assignmentId, ct).ConfigureAwait(false);
        if (!revokeResult.IsSuccess)
        {
            AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.AtomicRoleChangeFailed(EndpointLogger, userIdString,
                revokeResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(revokeResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why after the delete and not before: every token issued up to this moment is cut off, and
        // any sign-in from here on reads the assignments without the role, so no token can be
        // issued in between that still carries it.
        var ended = await _revocations.RevokeAll(userId, DateTimeOffset.UtcNow, ct).ConfigureAwait(false);

        // Recorded even when they are not ended: the assignment is gone, and the request sent again finds nothing to record.
        var audited = await RoleChangeAudit.RecordUserRole(Resolve<IAdministrativeAudit>(), User, "RoleRevoked", userId,
            roleName, roleName, null).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            Result answer = audited.IsSuccess
                ? ended.Caused(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RoleRevokedSessionsNotEnded(EndpointLogger, requestedRoleName, userIdString))
                : Failure.Combine([ended, audited.Caused(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RoleRevokedSessionsNotEndedNorAudited(EndpointLogger, requestedRoleName, userIdString, audited.CurrentMessage))]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!audited.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                audited.Caused(AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.RoleRevokedNotAudited(EndpointLogger, requestedRoleName, userIdString, audited.CurrentMessage)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog<RevokeUserRoleEndpointBase>.UserRoleRevoked(EndpointLogger, requestedRoleName, userIdString);
        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
