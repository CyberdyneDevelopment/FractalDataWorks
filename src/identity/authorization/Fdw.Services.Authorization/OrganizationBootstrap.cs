using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// Gives a new organization its starting roles and first administrator, acting for the tenant that owns it (FDW-1758).
/// </summary>
/// <remarks>
/// The roles are copied as they stand, with the same permissions and the same built-in marks; each is judged by the grant rule first, so a
/// caller who does not hold what a role carries copies none of them. Nothing is named here: the roles and the first administrator's role are
/// whatever the organization copied from has and the caller names.
/// </remarks>
public sealed class OrganizationBootstrap : IOrganizationBootstrap
{
    private readonly OrganizationRoleRows _roles;
    private readonly TenantOrgAccessConfigurationProvider _access;
    private readonly IGrantRule _grantRule;
    private readonly ILogger<OrganizationBootstrap> _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationBootstrap"/> class.</summary>
    /// <param name="roles">Reads and writes the roles of organizations.</param>
    /// <param name="access">Reads and writes the people's access rows.</param>
    /// <param name="grantRule">Judges whether the caller holds what a role carries.</param>
    /// <param name="logger">The logger.</param>
    public OrganizationBootstrap(
        IOrganizationRoleConfigurationProvider roles,
        TenantOrgAccessConfigurationProvider access,
        IGrantRule grantRule,
        ILogger<OrganizationBootstrap>? logger)
    {
        _access = access;
        _grantRule = grantRule;
        _logger = logger ?? NullLogger<OrganizationBootstrap>.Instance;
        _roles = new OrganizationRoleRows(roles, _logger);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<OrganizationRoleView>>> CopyRoles(
        Guid tenantId, Guid fromOrganizationId, Guid toOrganizationId, CancellationToken cancellationToken = default)
    {
        var read = await _roles.Of(fromOrganizationId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } templates)
        {
            return read.PassUp<IReadOnlyList<OrganizationRoleView>>();
        }

        if (templates.Count == 0)
        {
            return Failure.From(OrganizationBootstrapLog<OrganizationBootstrap>.NothingToCopy(_logger, fromOrganizationId));
        }

        // Why every role is judged before any is written: a refusal must leave the new organization with no roles at all.
        foreach (var template in templates)
        {
            var allowed = _grantRule.CanDefine(PermissionsOf(template), tenantId);
            if (!allowed.IsSuccess)
            {
                return allowed.PassUp<IReadOnlyList<OrganizationRoleView>>();
            }
        }

        var copied = await _roles.Copy(templates, toOrganizationId, cancellationToken).ConfigureAwait(false);
        if (!copied.IsSuccess)
        {
            return copied.PassUp<IReadOnlyList<OrganizationRoleView>>();
        }

        OrganizationBootstrapLog<OrganizationBootstrap>.RolesCopied(_logger, fromOrganizationId, toOrganizationId, templates.Count);
        return Result<IReadOnlyList<OrganizationRoleView>>.Succeeded([.. templates.Select(ViewOf)]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<OrganizationMemberChange>> GiveRole(
        Guid tenantId, Guid organizationId, Guid userId, string roleName, CancellationToken cancellationToken = default)
    {
        var read = await _roles.Of(organizationId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } roles)
        {
            return read.PassUp<OrganizationMemberChange>();
        }

        var role = roles.FirstOrDefault(candidate => string.Equals(candidate.RoleName, roleName, StringComparison.OrdinalIgnoreCase));
        if (role is null)
        {
            return Failure.From(OrganizationAccessLog<OrganizationBootstrap>.RoleNotFound(_logger, organizationId, roleName));
        }

        var permissions = PermissionsOf(role);
        var allowed = _grantRule.CanDefine(permissions, tenantId);
        if (!allowed.IsSuccess)
        {
            return allowed.PassUp<OrganizationMemberChange>();
        }

        var replaced = await _access.Replace(userId, tenantId, organizationId, role.RoleName, permissions, cancellationToken).ConfigureAwait(false);
        if (!replaced.IsSuccess)
        {
            return replaced.PassUp<OrganizationMemberChange>();
        }

        OrganizationAccessLog<OrganizationBootstrap>.MemberGiven(_logger, userId, role.RoleName, organizationId);
        return Result<OrganizationMemberChange>.Succeeded(new OrganizationMemberChange(null, role.RoleName));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Clear(Guid tenantId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        var members = await _access.Members(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        if (!members.HasSucceeded(out var membersValue) || membersValue is not { } rows)
        {
            return members.PassUp();
        }

        foreach (var userId in rows.Select(row => row.UserId).Distinct())
        {
            var cleared = await _access.Clear(userId, tenantId, organizationId, cancellationToken).ConfigureAwait(false);
            if (!cleared.IsSuccess)
            {
                return cleared;
            }
        }

        var removed = await _roles.Remove(organizationId, cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            return removed;
        }

        OrganizationBootstrapLog<OrganizationBootstrap>.Cleared(_logger, organizationId);
        return Result.Succeeded();
    }

    private static IReadOnlyList<string> PermissionsOf(IOrganizationRoleImplementationConfiguration role)
        => [.. role.Permissions.Select(permission => permission.PermissionName)];

    private static OrganizationRoleView ViewOf(IOrganizationRoleImplementationConfiguration role)
        => new(role.RoleName, role.Description, role.IsBuiltIn, PermissionsOf(role));
}
