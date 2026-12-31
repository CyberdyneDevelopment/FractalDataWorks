using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// The people in an organization and the one role each holds there, kept as access rows (FDW-1593).
/// </summary>
/// <remarks>
/// A person's rows in an organization are replaced as a whole when they are given a role, so they hold one role there and exactly its
/// permissions. The roles are read through <see cref="IOrganizationRoles"/>, which applies the organization check itself.
/// </remarks>
public sealed class OrganizationMembers : IOrganizationMembers
{
    private readonly IOrganizationScope _scope;
    private readonly IOrganizationRoles _roles;
    private readonly TenantOrgAccessConfigurationProvider _access;
    private readonly IGrantRule _grantRule;
    private readonly ILogger<OrganizationMembers> _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationMembers"/> class.</summary>
    /// <param name="scope">Judges whether the caller may administer the organization.</param>
    /// <param name="roles">Reads the roles of the organization.</param>
    /// <param name="access">Reads and writes the access rows.</param>
    /// <param name="grantRule">Judges whether the caller holds what a role carries.</param>
    /// <param name="logger">The logger.</param>
    public OrganizationMembers(
        IOrganizationScope scope,
        IOrganizationRoles roles,
        TenantOrgAccessConfigurationProvider access,
        IGrantRule grantRule,
        ILogger<OrganizationMembers>? logger)
    {
        _scope = scope;
        _roles = roles;
        _access = access;
        _grantRule = grantRule;
        _logger = logger ?? NullLogger<OrganizationMembers>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<OrganizationMemberChange>> Give(Guid organizationId, Guid userId, string roleName, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<OrganizationMemberChange>();
        }

        var role = await _roles.Get(organizationId, roleName, cancellationToken).ConfigureAwait(false);
        if (!role.HasSucceeded(out var roleValue) || roleValue is null)
        {
            return role.PassUp<OrganizationMemberChange>();
        }

        // Why before anything is written: the caller may give only what they hold themselves (FDW-1577), and a refusal must leave the
        // person's access as it was.
        var allowed = _grantRule.CanDefine(roleValue.Permissions, tenantValue);
        if (!allowed.IsSuccess)
        {
            return allowed.PassUp<OrganizationMemberChange>();
        }

        var held = await _access.Get(userId, tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is null)
        {
            return held.PassUp<OrganizationMemberChange>();
        }

        var replaced = await _access.Replace(userId, tenantValue, organizationId, roleValue.Name, roleValue.Permissions, cancellationToken).ConfigureAwait(false);
        if (!replaced.IsSuccess)
        {
            return replaced.PassUp<OrganizationMemberChange>();
        }

        OrganizationAccessLog<OrganizationMembers>.MemberGiven(_logger, userId, roleValue.Name, organizationId);
        return Result<OrganizationMemberChange>.Succeeded(new OrganizationMemberChange(heldValue.Count > 0 ? heldValue[0].RoleName : null, roleValue.Name));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Remove(Guid organizationId, Guid userId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<string>();
        }

        var held = await _access.Get(userId, tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is null)
        {
            return held.PassUp<string>();
        }

        if (heldValue.Count == 0)
        {
            return Failure.From(OrganizationAccessLog<OrganizationMembers>.MemberNotFound(_logger, userId, organizationId));
        }

        var cleared = await _access.Clear(userId, tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!cleared.IsSuccess)
        {
            return cleared.PassUp<string>();
        }

        OrganizationAccessLog<OrganizationMembers>.MemberRemoved(_logger, userId, organizationId);
        return Result<string>.Succeeded(heldValue[0].RoleName);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<OrganizationMember>>> List(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Read, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<IReadOnlyList<OrganizationMember>>();
        }

        var rows = await _access.Members(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            return rows.PassUp<IReadOnlyList<OrganizationMember>>();
        }

        return Result<IReadOnlyList<OrganizationMember>>.Succeeded([.. rowsValue.GroupBy(row => row.UserId).Select(person => new OrganizationMember(person.Key, person.First().RoleName))]);
    }
}
