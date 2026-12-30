using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Commands;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for setting (replacing) permissions on a role.
/// All deletes and inserts run in a single database transaction:
/// either everything commits or nothing does.
/// </summary>
public abstract class SetRolePermissionsEndpointBase : Endpoint<SetRolePermissionsRequest, List<PermissionSummaryDto>>
{
    // The domain and implementation a role-permission row is written under. These are values the
    // seed already writes (authz.RolePermission Domain/Implementation = 'RolePermission'), not names
    // this endpoint chooses: a save under any other pair produces a row nothing composes on a read.
    private const string RolePermissionDomain = "RolePermission";
    private const string RolePermissionImplementation = "RolePermission";

    /// <summary>Initializes a new instance of the <see cref="SetRolePermissionsEndpointBase"/> class.</summary>
        private readonly IRolePermissionConfigurationProvider _rolePermissionProvider;
    private readonly IRoleConfigurationProvider _roleProvider;
    private readonly IPermissionConfigurationProvider _permissionProvider;
    private readonly ISystemRoleConfiguration _systemRoleConfiguration;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<SetRolePermissionsEndpointBase> EndpointLogger { get; }

    private readonly ITenantContext? _tenantContext;
    private readonly IUserRoleConfigurationProvider _userRoles;
    private readonly ITokenRevocationStore _revocations;

    /// <summary>Initializes a new instance of the <see cref="SetRolePermissionsEndpointBase"/> class.</summary>
    protected SetRolePermissionsEndpointBase(ILogger<SetRolePermissionsEndpointBase> logger, IRolePermissionConfigurationProvider rolePermissionProvider,
        IRoleConfigurationProvider roleProvider,
        IPermissionConfigurationProvider permissionProvider,
        ISystemRoleConfiguration systemRoleConfiguration,
        IUserRoleConfigurationProvider userRoles,
        ITokenRevocationStore revocations,
        ITenantContext? tenantContext = null)
    {
        _userRoles = userRoles;
        _revocations = revocations;
        EndpointLogger = logger;
        _rolePermissionProvider = rolePermissionProvider;
        _roleProvider = roleProvider;
        _permissionProvider = permissionProvider;
        _systemRoleConfiguration = systemRoleConfiguration;
        _tenantContext = tenantContext;
    }


    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "settings/role:write".
    /// </summary>
    protected virtual string WritePolicy => "settings/role:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/roles/{Name}/permissions");
        Policies(WritePolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SetRolePermissionsRequest req, CancellationToken ct)
    {
        
        AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SettingRolePermissions(EndpointLogger, req.Name);

        if (_systemRoleConfiguration.IsSystemRole(req.Name))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsSystemRoleImmutable(EndpointLogger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var roleResult = await _roleProvider.Get(req.Name, ct).ConfigureAwait(false);
        if (!roleResult.HasSucceeded(out var roleResultValue))
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, req.Name,
                roleResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(roleResult, HttpContext)).ConfigureAwait(false);
            return;
        }
        if (roleResultValue is null)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RoleNotFound(EndpointLogger, req.Name);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsRoleNotFound(EndpointLogger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }
        var role = roleResultValue;
        AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RoleResolved(EndpointLogger, req.Name, role.Id);

        // Omitted (null) means the caller did not send a permissions field at all, so the role's
        // current set is left untouched -- reads it back rather than replacing it with nothing. An
        // explicit empty list is still a real request to strip every permission.
        if (req.PermissionNames is null)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RolePermissionsLeftUnchanged(EndpointLogger, req.Name);
            await SendUnchangedPermissions(req.Name, role, ct).ConfigureAwait(false);
            return;
        }

        var authContext = Resolve<IAuthenticationContextAccessor>();
        var owningTenant = await MayChange(role, authContext.Current, ct).ConfigureAwait(false);
        if (owningTenant is null)
            return;

        AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.ReplacingRolePermissions(EndpointLogger, req.Name, req.PermissionNames.Count);

        var resolved = await ResolveRequested(req.Name, req.PermissionNames, ct).ConfigureAwait(false);
        if (resolved is null)
            return;

        // Why after the names resolve and before anything is written: a role may carry only what its definer holds
        // themselves (FDW-1577), and a refusal must touch nothing.
        var allowed = Resolve<IGrantRule>().CanDefine([.. resolved.Select(p => p.Name)], owningTenant.Value);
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

        var existingMappingsResult = await _rolePermissionProvider
            .Find<IRolePermissionImplementationConfiguration>(rp => rp.RoleId == role.Id, ct).ConfigureAwait(false);
        if (!existingMappingsResult.HasSucceeded(out var existingMappings))
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, req.Name,
                existingMappingsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existingMappingsResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existingMappings is null)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, req.Name,
                existingMappingsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsExistingMappingsReturnedNothing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.ExistingRolePermissionsLoaded(EndpointLogger, req.Name, existingMappings.Count);
        AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RolePermissionDelta(EndpointLogger, req.Name,
            existingMappings.Count, resolved.Count);

        var set = await SetPermissions(req, role, resolved, existingMappings, authContext, owningTenant.Value, ct).ConfigureAwait(false);
        if (!set.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(set, HttpContext)).ConfigureAwait(false);
            return;
        }

        await EndSessionsAndRecord(req.Name, role.Id, resolved, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Resolves the requested permission names against the catalogue, answering the refusal when the catalogue
    /// cannot be read, is empty, or does not hold every name.
    /// </summary>
    /// <returns>The resolved permissions; null when a response has already been sent.</returns>
    private async Task<List<PermissionSummaryDto>?> ResolveRequested(string roleName, IList<string> permissionNames, CancellationToken ct)
    {
        var allPermissionsResult = await _permissionProvider.Get(ct).ConfigureAwait(false);
        if (!allPermissionsResult.HasSucceeded(out var allPermissions))
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, roleName,
                allPermissionsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(allPermissionsResult, HttpContext)).ConfigureAwait(false);
            return null;
        }

        if (allPermissions is null)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, roleName,
                allPermissionsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsPermissionCatalogReturnedNothing(EndpointLogger, roleName)), HttpContext)).ConfigureAwait(false);
            return null;
        }
        AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.PermissionCatalogLoaded(EndpointLogger, allPermissions.Count);

        // Why Critical and refused: the read SUCCEEDED and returned nothing, so no name can ever
        // resolve. Every set would be refused below with "not found" per name, which reads as a
        // caller mistake and hides that the catalogue itself is missing.
        if (allPermissions.Count == 0)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.PermissionCatalogEmpty(EndpointLogger, roleName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsPermissionCatalogEmpty(EndpointLogger, roleName)), HttpContext)).ConfigureAwait(false);
            return null;
        }

        var (resolved, unresolved) = ResolvePermissions(permissionNames, allPermissions);

        // Why refuse rather than apply what resolved: applying part of a set the caller did not ask
        // for is a silent wrong answer. Refused before the existing mappings are read, so a rejected
        // request touches nothing.
        if (unresolved.Count > 0)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.PermissionNamesNotResolved(EndpointLogger, roleName,
                unresolved.Count, string.Join(", ", unresolved));
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsUnknownPermission(EndpointLogger, roleName, string.Join(", ", unresolved))), HttpContext)).ConfigureAwait(false);
            return null;
        }

        return resolved;
    }

    /// <summary>
    /// Decides whether the caller may change what <paramref name="role"/> grants, and answers the refusal when not.
    /// </summary>
    /// <remarks>The rule is <see cref="RoleChangeScope"/>'s, shared with the route that deletes a role (FDW-8504).</remarks>
    /// <returns>The role's owning tenant when the change may go ahead; null when a response has already been sent.</returns>
    private async Task<Guid?> MayChange(IRoleImplementationConfiguration role, IAuthenticationContext? caller, CancellationToken ct)
    {
        var owner = RoleChangeScope.Owner(
            role, _systemRoleConfiguration.IsPlatformAdmin(User), caller?.ActiveTenantId, EndpointLogger,
            () => AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsRoleTenantNotRecorded(EndpointLogger, role.Name),
            () => AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsSharedRoleRoleIsSharedByEvery(EndpointLogger, role.Name),
            () => AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsOtherTenantRoleRoleBelongsToAnotherTenant(EndpointLogger, role.Name));
        if (owner.HasSucceeded(out var ownerValue))
            return ownerValue;

        await Send.ResultAsync(ResultHttpStatusMapper.Answer(owner, HttpContext)).WaitAsync(ct).ConfigureAwait(false);
        return null;
    }

    /// <summary>
    /// Ends the live sessions of every holder of the role, because what the role grants changed and no holder may keep a token issued under
    /// the old set (FDW-875), records the change, and answers. The permission set is stored by now: a failure here says so, and the same
    /// request sent again ends the sessions and records the change (FDW-8504).
    /// </summary>
    private async Task EndSessionsAndRecord(string roleName, Guid roleId, List<PermissionSummaryDto> resolved, CancellationToken ct)
    {
        var ended = await RoleHolderSessions.End(_userRoles, _revocations, roleId, roleName, EndpointLogger, ct).ConfigureAwait(false);

        // Recorded even when they are not ended: the new set is stored.
        var audited = await RoleChangeAudit.RecordRole(Resolve<IAdministrativeAudit>(), User, "RolePermissionsSet", roleName,
            null, string.Join(", ", resolved.Select(p => p.Name).Order(StringComparer.OrdinalIgnoreCase))).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            Result answer = audited.IsSuccess
                ? ended.Caused(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RolePermissionsSetSessionsNotEnded(EndpointLogger, roleName, ended.CurrentMessage))
                : Failure.Combine([ended, audited.Caused(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RolePermissionsSetSessionsNotEndedNorAudited(EndpointLogger, roleName, audited.CurrentMessage))]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!audited.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                audited.Caused(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RolePermissionsSetNotAudited(EndpointLogger, roleName, audited.CurrentMessage)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(resolved, ct).ConfigureAwait(false);
    }

    /// <summary>Sends the role's current permission set unmodified, for an omitted permissions field.</summary>
    private async Task SendUnchangedPermissions(string roleName, IRoleImplementationConfiguration role, CancellationToken ct)
    {
        var currentResult = await _rolePermissionProvider
            .Find<IRolePermissionImplementationConfiguration>(rp => rp.RoleId == role.Id, ct).ConfigureAwait(false);
        if (!currentResult.HasSucceeded(out var current))
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, roleName, currentResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(currentResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (current is null)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, roleName, currentResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsCurrentReturnedNothing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var currentPermissionsResult = await _permissionProvider.Get(ct).ConfigureAwait(false);
        if (!currentPermissionsResult.HasSucceeded(out var currentPermissions))
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, roleName, currentPermissionsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(currentPermissionsResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (currentPermissions is null)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AuthorizationReadFailed(EndpointLogger, roleName, currentPermissionsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.SetRolePermissionsCurrentPermissionsReturnedNothing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var unchanged = current
            .Join(currentPermissions, rp => rp.PermissionId, p => p.Id, (_, p) => new PermissionSummaryDto
            {
                Id = p.Id,
                Name = p.Name,
                Domain = p.Domain,
                Resource = p.Resource,
                Action = p.Action,
                Scope = p.Scope,
                DisplayName = p.DisplayName,
                Description = p.Description
            }).ToList();

        await Send.OkAsync(unchanged, ct).ConfigureAwait(false);
    }

    // Why both lists: a name that does not resolve is a caller error, not an empty answer. Dropping
    // it silently applied a set the caller never asked for and still reported success, so the
    // unresolved names come back with the resolved ones and the handler refuses the whole set.
    private (List<PermissionSummaryDto> Resolved, List<string> Unresolved) ResolvePermissions(
        IList<string> permissionNames,
        IReadOnlyList<IPermissionImplementationConfiguration> allPermissions)
    {
        var orgPrefix = _tenantContext?.CurrentTenant?.OrgPrefix;
        var tenantPrefix = string.IsNullOrEmpty(orgPrefix) ? null : orgPrefix + ":";
        var resolved = new List<PermissionSummaryDto>();
        var unresolved = new List<string>();

        foreach (var rawName in permissionNames)
        {
            var permName = StripTenantPrefix(rawName, tenantPrefix);
            if (permName is null)
            {
                unresolved.Add(rawName);
                continue;
            }

            var perm = allPermissions.FirstOrDefault(p => string.Equals(p.Name, permName, StringComparison.OrdinalIgnoreCase));
            if (perm is null)
            {
                unresolved.Add(rawName);
                continue;
            }

            resolved.Add(new PermissionSummaryDto
            {
                Id = perm.Id,
                Name = perm.Name,
                Domain = perm.Domain,
                Resource = perm.Resource,
                Action = perm.Action,
                Scope = perm.Scope,
                DisplayName = perm.DisplayName,
                Description = perm.Description
            });
        }

        return (resolved, unresolved);
    }

    /// <summary>
    /// Replaces the role's permission set in one operation.
    /// </summary>
    /// <remarks>
    /// The provider applies the whole set in a single unit of work, so the role ends up holding the
    /// set it was given or the set it already had, never a mixture. This used to delete and save a
    /// row at a time, and a comment here predicted that making Save and Delete transactional would
    /// fix it on its own. It does not: each row would still commit separately, which is what left a
    /// half-applied set behind.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SetPermissions(
        SetRolePermissionsRequest req,
        IRoleImplementationConfiguration role,
        List<PermissionSummaryDto> resolved,
        IReadOnlyList<IRolePermissionImplementationConfiguration> existingMappings,
        IAuthenticationContextAccessor authContext,
        Guid owningTenant,
        CancellationToken ct)
    {
        var assignedBy = authContext.Current?.UserId;
        var mappings = resolved.ConvertAll(perm => (IRolePermissionImplementationConfiguration)new RolePermissionImplementationConfiguration
        {
            Id = Guid.NewGuid(),
            // The seed writes this name as {roleName}:{permissionName} (r.Name + ':' + p.Name);
            // minting it from ids instead produces a row the seed's own idempotence check misses.
            Name = $"{role.Name}:{perm.Name}",
            RoleId = role.Id,
            PermissionId = perm.Id,
            AssignedBy = assignedBy,
            AssignedAt = DateTimeOffset.UtcNow
        });

        // Why elevated, for the role's tenant: a grant counts only when it is owned by the role's own tenant,
        // and the store records the tenant a write runs in. A platform administrator changing a shared role acts
        // in the global tenant, so without this the grants would belong to global and count nowhere. MayChange
        // has already decided the caller may make this write; the scope decides only whose rows it writes.
        Result replaced;
        using (new SystemAuthenticationContextScope(authContext, owningTenant))
        {
            replaced = await _rolePermissionProvider.ReplacePermissions(
                existingMappings.Select(m => m.Id).ToList(), mappings, ct).ConfigureAwait(false);
        }
        if (replaced.IsCancelled)
            return replaced;

        if (!replaced.IsSuccess)
        {
            AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.AtomicRoleChangeFailed(EndpointLogger, req.Name, replaced.CurrentMessage);
            OnPermissionUpdateFailed(req.Name);
            return replaced;
        }

        AuthorizationEndpointLog<SetRolePermissionsEndpointBase>.RolePermissionsUpdated(EndpointLogger, req.Name, resolved.Count);
        return Result.Succeeded();
    }

    protected virtual void OnPermissionUpdateFailed(string roleName)
    {
    }

    private static string? StripTenantPrefix(string rawName, string? tenantPrefix)
    {
        if (tenantPrefix is not null
            && rawName.StartsWith(tenantPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return rawName.Substring(tenantPrefix.Length);
        }

        // If the tenant has a prefix configured AND the inbound name carries a 3-segment
        // shape ("something:resource:action"), the leading segment is a foreign prefix.
        if (tenantPrefix is not null
            && rawName.Contains(':', StringComparison.Ordinal)
            && rawName.Split(':').Length > 2)
        {
            return null;
        }

        // No tenant prefix configured, or caller already sent the bare "{resource}:{action}".
        return rawName;
    }
}
