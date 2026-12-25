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

namespace Fdw.Services.Authorization;

/// <summary>Reads, copies and removes all the roles of one organization.</summary>
/// <remarks>It judges nobody: its callers decide who may copy a role.</remarks>
internal sealed class OrganizationRoleRows
{
    private const string RoleDomain = "OrganizationRole";

    private readonly IOrganizationRoleConfigurationProvider _roles;
    private readonly ILogger _logger;

    internal OrganizationRoleRows(IOrganizationRoleConfigurationProvider roles, ILogger logger)
    {
        _roles = roles;
        _logger = logger;
    }

    internal async Task<IGenericResult<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>> Of(Guid organizationId, CancellationToken cancellationToken)
    {
        var all = await _roles.Get(ConfigurationLevels.Children, cancellationToken).ConfigureAwait(false);
        return all.IsSuccess && all.Value is { } roles
            ? GenericResult<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Success(
                [.. roles.Where(role => role.OrganizationId == organizationId && role.IsCurrent && !role.IsDeleted)])
            : UpstreamFailure.Of(all, OrganizationAccessLog.ReadFailed(_logger, $"The roles of organization '{organizationId}'", all.CurrentMessage))
                .ToNewResult<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>();
    }

    internal async Task<IGenericResult> Copy(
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
            if (saved.IsFailure)
            {
                return GenericResult.Caused(saved, OrganizationAccessLog.WriteFailed(_logger, $"Role '{role.RoleName}' of organization '{toOrganizationId}'", saved.CurrentMessage));
            }
        }

        return GenericResult.Success();
    }

    internal async Task<IGenericResult> Remove(Guid organizationId, CancellationToken cancellationToken)
    {
        var read = await Of(organizationId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } roles)
        {
            return read;
        }

        foreach (var role in roles)
        {
            var removed = await _roles.Delete(NameOf(organizationId, role.RoleName), cancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return GenericResult.Caused(removed, OrganizationAccessLog.WriteFailed(_logger, $"Role '{role.RoleName}' of organization '{organizationId}'", removed.CurrentMessage));
            }
        }

        return GenericResult.Success();
    }

    private static string NameOf(Guid organizationId, string roleName) => $"{organizationId}:{roleName}";
}
