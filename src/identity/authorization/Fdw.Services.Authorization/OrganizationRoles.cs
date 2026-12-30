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
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// The roles an organization defines for its own members, kept as managed configuration and mirrored into the access rows of the people
/// who hold them (FDW-1593).
/// </summary>
/// <remarks>
/// A role is saved under the name <c>{OrganizationId}:{RoleName}</c>, so the same role name can exist in two organizations. There is no
/// transaction across the saves and the access rows of the holders, so a change refreshes the holders after it is saved and reports a
/// holder it could not refresh (logged as critical): that person's access is out of date until the change is repeated.
/// </remarks>
public sealed class OrganizationRoles : IOrganizationRoles
{
    private const string RoleDomain = "OrganizationRole";

    private readonly IOrganizationScope _scope;
    private readonly IOrganizationRoleConfigurationProvider _roles;
    private readonly TenantOrgAccessConfigurationProvider _access;
    private readonly IGrantRule _grantRule;
    private readonly ILogger<OrganizationRoles> _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationRoles"/> class.</summary>
    /// <param name="scope">Judges whether the caller may administer the organization.</param>
    /// <param name="roles">Reads and writes the role definitions.</param>
    /// <param name="access">Reads and writes the access rows of the people who hold the roles.</param>
    /// <param name="grantRule">Judges whether the caller holds what a role carries.</param>
    /// <param name="logger">The logger.</param>
    public OrganizationRoles(
        IOrganizationScope scope,
        IOrganizationRoleConfigurationProvider roles,
        TenantOrgAccessConfigurationProvider access,
        IGrantRule grantRule,
        ILogger<OrganizationRoles>? logger)
    {
        _scope = scope;
        _roles = roles;
        _access = access;
        _grantRule = grantRule;
        _logger = logger ?? NullLogger<OrganizationRoles>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<OrganizationRoleView>> Define(
        Guid organizationId, string roleName, string? description, IReadOnlyList<string> permissions, CancellationToken cancellationToken = default)
    {
        var judged = await Judge(organizationId, roleName, permissions, cancellationToken).ConfigureAwait(false);
        if (!judged.HasSucceeded(out var judgedValue) || judgedValue is null)
        {
            return judged.PassUp<OrganizationRoleView>();
        }

        var existing = await Find(organizationId, roleName, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp<OrganizationRoleView>();
        }

        if (existingValue is not null)
        {
            return Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleExists(_logger, organizationId, roleName));
        }

        var saved = await Save(organizationId, roleName, description, false, judgedValue.Permissions, null, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<OrganizationRoleView>();
        }

        OrganizationAccessLog<OrganizationRoles>.RoleDefined(_logger, roleName, organizationId, judgedValue.Permissions.Count);
        return Result<OrganizationRoleView>.Succeeded(new OrganizationRoleView(roleName, description, false, judgedValue.Permissions));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<OrganizationRoleView>> Redefine(
        Guid organizationId, string roleName, string? description, IReadOnlyList<string> permissions, CancellationToken cancellationToken = default)
    {
        var judged = await Judge(organizationId, roleName, permissions, cancellationToken).ConfigureAwait(false);
        if (!judged.HasSucceeded(out var judgedValue) || judgedValue is null)
        {
            return judged.PassUp<OrganizationRoleView>();
        }

        var existing = await Find(organizationId, roleName, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue) || existingValue is null)
        {
            return !existing.IsNone
                ? existing.PassUp<OrganizationRoleView>()
                : Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleNotFound(_logger, organizationId, roleName));
        }

        var saved = await Save(organizationId, roleName, description, existingValue.IsBuiltIn, judgedValue.Permissions, existingValue, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<OrganizationRoleView>();
        }

        var refreshed = await Refresh(organizationId, judgedValue.TenantId, roleName, judgedValue.Permissions, cancellationToken).ConfigureAwait(false);
        return !refreshed.IsSuccess
            ? refreshed.PassUp<OrganizationRoleView>()
            : Result<OrganizationRoleView>.Succeeded(new OrganizationRoleView(roleName, description, existingValue.IsBuiltIn, judgedValue.Permissions));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(Guid organizationId, string roleName, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp();
        }

        var existing = await Find(organizationId, roleName, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp();
        }

        if (existingValue is null)
        {
            return Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleNotFound(_logger, organizationId, roleName));
        }

        if (existingValue.IsBuiltIn)
        {
            return Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleBuiltIn(_logger, roleName, organizationId));
        }

        var holders = await Holders(organizationId, tenantValue, roleName, cancellationToken).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue) || holdersValue is null)
        {
            return holders.PassUp();
        }

        if (holdersValue.Count > 0)
        {
            return Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleHeld(_logger, roleName, organizationId, holdersValue.Count));
        }

        var removed = await _roles.Delete(NameOf(organizationId, roleName), cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (removed.IsCancelled)
            return removed;

        if (removed.IsFailure)
        {
            return removed.Caused(OrganizationAccessLog<OrganizationRoles>.WriteFailed(_logger, $"Role '{roleName}' of organization '{organizationId}'", removed.CurrentMessage));
        }

        OrganizationAccessLog<OrganizationRoles>.RoleDeleted(_logger, roleName, organizationId);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<OrganizationRoleView>> Get(Guid organizationId, string roleName, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Read, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out _))
        {
            return tenant.PassUp<OrganizationRoleView>();
        }

        var existing = await Find(organizationId, roleName, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue) || existingValue is null)
        {
            return !existing.IsNone
                ? existing.PassUp<OrganizationRoleView>()
                : Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleNotFound(_logger, organizationId, roleName));
        }

        return Result<OrganizationRoleView>.Succeeded(ViewOf(existingValue));
    }

    /// <inheritdoc />
    /// <remarks>The search is in the one query that reads the roles, with each role's own description (FDW-8147); the organization is kept after the read, as
    /// it is a field of the role's own row.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<OrganizationRoleView>>> List(Guid organizationId, DomainSearch? search, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Read, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out _))
        {
            return tenant.PassUp<IReadOnlyList<OrganizationRoleView>>();
        }

        var all = await _roles.ReadEvery([], search, ConfigurationLevels.Children, ConfigurationReadOptions.Whole, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (all.IsCancelled)
            return all.PassUp<IReadOnlyList<OrganizationRoleView>>();

        if (!all.HasSucceeded(out var allValue) || allValue is null)
        {
            return UpstreamFailure.Of(all.WithoutValue(), OrganizationAccessLog<OrganizationRoles>.ReadFailed(_logger, $"The roles of organization '{organizationId}'", all.CurrentMessage))
                .PassUp<IReadOnlyList<OrganizationRoleView>>();
        }

        return Result<IReadOnlyList<OrganizationRoleView>>.Succeeded([.. allValue.Where(role => Live(role, organizationId)).OrderBy(role => role.RoleName, StringComparer.OrdinalIgnoreCase).Select(ViewOf)]);
    }

    // The checks every define and redefine makes first, in the order that discloses least: the organization the caller may administer,
    // a name, at least one permission, and the caller holding every permission the role carries.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Judged>> Judge(Guid organizationId, string roleName, IReadOnlyList<string> permissions, CancellationToken cancellationToken)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<Judged>();
        }

        if (string.IsNullOrWhiteSpace(roleName))
        {
            return Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleNameRequired(_logger, organizationId));
        }

        var distinct = permissions.Where(permission => !string.IsNullOrWhiteSpace(permission)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (distinct.Count == 0)
        {
            return Failure.From(OrganizationAccessLog<OrganizationRoles>.RoleNeedsPermission(_logger, roleName, organizationId));
        }

        var allowed = _grantRule.CanDefine(distinct, tenantValue);
        return !allowed.IsSuccess
            ? allowed.PassUp<Judged>()
            : Result<Judged>.Succeeded(new Judged(tenantValue, distinct));
    }

    private sealed record Judged(Guid TenantId, IReadOnlyList<string> Permissions);

    private static string NameOf(Guid organizationId, string roleName) => $"{organizationId}:{roleName}";

    private static bool Live(IOrganizationRoleImplementationConfiguration role, Guid organizationId)
        => role.OrganizationId == organizationId && role.IsCurrent && !role.IsDeleted;

    private static OrganizationRoleView ViewOf(IOrganizationRoleImplementationConfiguration role)
        => new(role.RoleName, role.Description, role.IsBuiltIn, [.. role.Permissions.Select(permission => permission.PermissionName)]);

    // The live role of an organization with this name, composed with its permissions; Success with a null value when there is none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IOrganizationRoleImplementationConfiguration?>> Find(Guid organizationId, string roleName, CancellationToken cancellationToken)
    {
        var all = await _roles.Get(ConfigurationLevels.Children, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (all.IsCancelled)
            return all.PassUp<IOrganizationRoleImplementationConfiguration?>();

        if (!all.HasSucceeded(out var allValue) || allValue is null)
        {
            return UpstreamFailure.Of(all.WithoutValue(), OrganizationAccessLog<OrganizationRoles>.ReadFailed(_logger, $"The roles of organization '{organizationId}'", all.CurrentMessage))
                .PassUp<IOrganizationRoleImplementationConfiguration?>();
        }

        return (allValue.FirstOrDefault(role => Live(role, organizationId) && string.Equals(role.RoleName, roleName, StringComparison.OrdinalIgnoreCase))) is { } found ? Result<IOrganizationRoleImplementationConfiguration?>.Succeeded(found) : Result<IOrganizationRoleImplementationConfiguration?>.NoValue();
    }

    // Writes the role: a new one when none is held, otherwise the held role updated under its own Id, so a role removed since it was read
    // is not brought back by the write.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Save(
        Guid organizationId, string roleName, string? description, bool isBuiltIn, IReadOnlyList<string> permissions,
        IOrganizationRoleImplementationConfiguration? held, CancellationToken cancellationToken)
    {
        var name = NameOf(organizationId, roleName);
        var role = new OrganizationRoleImplementationConfiguration
        {
            Name = name,
            OrganizationId = organizationId,
            RoleName = roleName,
            Description = description,
            IsBuiltIn = isBuiltIn,
            Permissions = [.. permissions.Select(permission => new OrganizationRolePermissionConfiguration { PermissionName = permission })],
        };
        if (held is not null)
        {
            role.Id = held.Id;
        }

        var saved = held is null
            ? await _roles.Save(role, RoleDomain, RoleDomain, name, cancellationToken).ConfigureAwait(false)
            : await _roles.Update(role, RoleDomain, RoleDomain, name, cancellationToken).ConfigureAwait(false);
        return saved.IsSuccess
            ? saved
            : saved.Caused(OrganizationAccessLog<OrganizationRoles>.WriteFailed(_logger, $"Role '{roleName}' of organization '{organizationId}'", saved.CurrentMessage));
    }

    // The people who hold a role: those with an access row naming it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Guid>>> Holders(Guid organizationId, Guid tenantId, string roleName, CancellationToken cancellationToken)
    {
        var rows = await _access.Members(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } read
            ? Result<IReadOnlyList<Guid>>.Succeeded([.. read.Where(row => string.Equals(row.RoleName, roleName, StringComparison.OrdinalIgnoreCase)).Select(row => row.UserId).Distinct()])
            : rows.PassUp<IReadOnlyList<Guid>>();
    }

    // After a role changed: every holder gets the permissions it carries now.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Refresh(
        Guid organizationId, Guid tenantId, string roleName, IReadOnlyList<string> permissions, CancellationToken cancellationToken)
    {
        var holders = await Holders(organizationId, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue) || holdersValue is null)
        {
            return holders.PassUp();
        }

        foreach (var userId in holdersValue)
        {
            var replaced = await _access.Replace(userId, tenantId, organizationId, roleName, permissions, cancellationToken).ConfigureAwait(false);
            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (replaced.IsCancelled)
                return replaced;

            if (replaced.IsFailure)
            {
                return replaced.Caused(OrganizationAccessLog<OrganizationRoles>.HolderNotRefreshed(_logger, roleName, organizationId, userId, replaced.CurrentMessage));
            }
        }

        OrganizationAccessLog<OrganizationRoles>.RoleRedefined(_logger, roleName, organizationId, holdersValue.Count);
        return Result.Succeeded();
    }
}
