using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization;

/// <summary>Reads, copies and removes all the roles of one organization.</summary>
/// <remarks>It judges nobody: its callers decide who may copy a role.</remarks>
internal sealed class OrganizationRoleRows
{
    private const string RoleDomain = "OrganizationRole";

    private readonly IOrganizationRoleConfigurationProvider _roles;
    private readonly ILogger<OrganizationRoleRows> _logger;

    internal OrganizationRoleRows(IOrganizationRoleConfigurationProvider roles, ILogger logger)
    {
        _roles = roles;
        _logger = logger.ForOwner<OrganizationRoleRows>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>> Of(Guid organizationId, CancellationToken cancellationToken)
    {
        var all = await _roles.Get(ConfigurationLevels.Children, cancellationToken).ConfigureAwait(false);
        // A cancel passes up whole, never as the failure below (FDW-6830).
        if (all.IsCancelled)
            return all.PassUp<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>();

        return all.HasSucceeded(out var allValue) && allValue is { } roles
            ? Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Succeeded(
                [.. roles.Where(role => role.OrganizationId == organizationId && role.IsCurrent && !role.IsDeleted)])
            : UpstreamFailure.Of(all.WithoutValue(), OrganizationAccessLog<OrganizationRoleRows>.ReadFailed(_logger, $"The roles of organization '{organizationId}'", all.CurrentMessage))
                .PassUp<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> Copy(
        IReadOnlyList<IOrganizationRoleImplementationConfiguration> roles, Guid toOrganizationId, CancellationToken cancellationToken)
    {
        foreach (var role in roles)
        {
            var name = NameOf(toOrganizationId, role.RoleName);
            var saved = await _roles.Save(
                new OrganizationRoleImplementationConfiguration
                {
                    Name = name,
                    OrganizationId = toOrganizationId,
                    RoleName = role.RoleName,
                    Description = role.Description,
                    IsBuiltIn = role.IsBuiltIn,
                    Permissions = [.. role.Permissions.Select(permission => new OrganizationRolePermissionConfiguration { PermissionName = permission.PermissionName })],
                },
                RoleDomain, RoleDomain, name, cancellationToken).ConfigureAwait(false);
            if (!saved.IsSuccess)
            {
                return saved.Caused(OrganizationAccessLog<OrganizationRoleRows>.WriteFailed(_logger, $"Role '{role.RoleName}' of organization '{toOrganizationId}'", saved.CurrentMessage));
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> Remove(Guid organizationId, CancellationToken cancellationToken)
    {
        var read = await Of(organizationId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } roles)
        {
            return read.PassUp();
        }

        foreach (var role in roles)
        {
            var removed = await _roles.Delete(NameOf(organizationId, role.RoleName), cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess)
            {
                return removed.Caused(OrganizationAccessLog<OrganizationRoleRows>.WriteFailed(_logger, $"Role '{role.RoleName}' of organization '{organizationId}'", removed.CurrentMessage));
            }
        }

        return Result.Succeeded();
    }

    private static string NameOf(Guid organizationId, string roleName) => $"{organizationId}:{roleName}";
}
