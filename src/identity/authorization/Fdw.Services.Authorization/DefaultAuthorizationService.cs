using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Configuration;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// Default implementation of <see cref="IFrameworkAuthorizationService"/>.
/// Enforces against the baked effective-permission set carried by the access token
/// (the <c>perm</c> claims). The 3-tier union (global/tenant/org) is resolved ONCE at
/// token-issue time by <see cref="UserPermissions"/> and stamped into the token;
/// per-request enforcement trusts those claims as authoritative and does not re-query the store.
/// </summary>
public sealed class DefaultAuthorizationService : IFrameworkAuthorizationService
{
    private readonly ILogger<DefaultAuthorizationService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAuthorizationService"/> class.
    /// </summary>
    public DefaultAuthorizationService(ILogger<DefaultAuthorizationService>? logger)
    {
        _logger = logger ?? NullLogger<DefaultAuthorizationService>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(21000, 21002)]
    public async Task<Result<bool>> Authorize(
        IAuthenticationContext context,
        string resource,
        string action,
        CancellationToken cancellationToken = default)
    {
        if (context is null)
            return Failure.From(AuthorizationLog<DefaultAuthorizationService>.AuthorizationContextNull(_logger));

        if (string.IsNullOrWhiteSpace(resource))
            return Failure.From(AuthorizationLog<DefaultAuthorizationService>.ResourceRequired(_logger));

        if (string.IsNullOrWhiteSpace(action))
            return Failure.From(AuthorizationLog<DefaultAuthorizationService>.ActionRequired(_logger));

        if (!context.IsAuthenticated)
        {
            AuthorizationLog<DefaultAuthorizationService>.AuthorizationDeniedNotAuthenticated(_logger, resource, action);
            return Result<bool>.Succeeded(false);
        }

        var userPermissions = await GetEffectivePermissions(context, cancellationToken).ConfigureAwait(false);

        if (userPermissions is null)
            return Result<bool>.Succeeded(false);

        var permissionName = $"{resource}:{action}";

        var hasPermission = PermissionCoverage.Covers(userPermissions, permissionName);

        if (hasPermission)
            AuthorizationLog<DefaultAuthorizationService>.AuthorizationGranted(_logger, context.UserId, permissionName);
        else
            AuthorizationLog<DefaultAuthorizationService>.AuthorizationDenied(_logger, context.UserId, permissionName);

        return Result<bool>.Succeeded(hasPermission);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000, 21003)]
    public Task<Result<bool>> HasRole(
        IAuthenticationContext context,
        string role,
        CancellationToken cancellationToken = default)
    {
        if (context is null)
            return Task.FromResult<Result<bool>>(
                Failure.From(AuthorizationLog<DefaultAuthorizationService>.AuthorizationContextNull(_logger)));

        if (string.IsNullOrWhiteSpace(role))
            return Task.FromResult<Result<bool>>(
                Failure.From(AuthorizationLog<DefaultAuthorizationService>.RoleRequired(_logger)));

        if (!context.IsAuthenticated)
            return Task.FromResult<Result<bool>>(Result<bool>.Succeeded(false));

        var userRoles = GetUserRoles(context);
        return Task.FromResult<Result<bool>>(
            Result<bool>.Succeeded(userRoles.Contains(role, StringComparer.OrdinalIgnoreCase)));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000, 21004)]
    public async Task<Result<bool>> HasPermission(
        IAuthenticationContext context,
        string permission,
        CancellationToken cancellationToken = default)
    {
        if (context is null)
            return Failure.From(AuthorizationLog<DefaultAuthorizationService>.AuthorizationContextNull(_logger));

        if (string.IsNullOrWhiteSpace(permission))
            return Failure.From(AuthorizationLog<DefaultAuthorizationService>.PermissionRequired(_logger));

        if (!context.IsAuthenticated)
            return Result<bool>.Succeeded(false);

        var userPermissions = await GetEffectivePermissions(context, cancellationToken).ConfigureAwait(false);

        if (userPermissions is null)
            return Result<bool>.Succeeded(false);

        return Result<bool>.Succeeded(PermissionCoverage.Covers(userPermissions, permission));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000)]
    public Task<Result<IEnumerable<string>>> GetRoles(
        IAuthenticationContext context,
        CancellationToken cancellationToken = default)
    {
        if (context is null)
            return Task.FromResult<Result<IEnumerable<string>>>(
                Failure.From(AuthorizationLog<DefaultAuthorizationService>.AuthorizationContextNull(_logger)));

        if (!context.IsAuthenticated)
            return Task.FromResult<Result<IEnumerable<string>>>(
                Result<IEnumerable<string>>.Succeeded(Enumerable.Empty<string>()));

        var roles = GetUserRoles(context);
        return Task.FromResult<Result<IEnumerable<string>>>(
            Result<IEnumerable<string>>.Succeeded(roles));
    }

    private static HashSet<string> GetUserRoles(IAuthenticationContext context)
    {
        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var role in context.Roles)
            roles.Add(role);

        return roles;
    }

    private Task<HashSet<string>?> GetEffectivePermissions(
        IAuthenticationContext context, CancellationToken cancellationToken)
    {
        var permissions = new HashSet<string>(context.Permissions, StringComparer.OrdinalIgnoreCase);

        AuthorizationLog<DefaultAuthorizationService>.ThreeTierPermissionsResolved(
            _logger, 0, 0, 0, permissions.Count, context.UserId);

        return Task.FromResult<HashSet<string>?>(permissions);
    }
}
