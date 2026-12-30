using System;
using System.Security.Claims;
using System.Threading;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Authorization.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Authorization.SystemRoleConfiguration;

/// <summary>
/// Reads system role name configuration from <see cref="SystemRoleMappingConfiguration"/> (the <c>SystemRoleMapping</c> row of the authorization store) and exposes the names as the
/// <see cref="ISystemRoleConfiguration"/> contract.
/// </summary>
/// <remarks>
/// <para>
/// Registration: singleton via <c>DefaultAuthorizationServiceType.Register</c>, built with the read of the row, not with the row: resolving the singleton reads nothing, because a
/// host's container is built and resolved before the store is there (a composition test, the Endpoints phase mapping its routes), and the row is the store's. The row is read the first
/// time a name is asked for, and once more nowhere: a read that fails is not remembered, so the next ask reads again, and no name is assumed while there is none.
/// <c>DefaultAuthorizationServiceType.Initialize</c> asks for the administrator role once, so a host whose store has no mapping stops at start, as it always did, and not at the first
/// authorization check.
/// </para>
/// <para>
/// Constructed with the row itself (direct construction, a test that states the names), it validates at once.
/// </para>
/// </remarks>
public sealed class DefaultSystemRoleConfiguration : ISystemRoleConfiguration
{
    private readonly Func<SystemRoleMappingConfiguration> _read;
    private readonly ILogger<DefaultSystemRoleConfiguration> _log;
    private readonly Lock _gate = new();
    private volatile Names? _names;

    /// <summary>
    /// Initializes a new instance of <see cref="DefaultSystemRoleConfiguration"/> over a mapping that is already known.
    /// </summary>
    /// <param name="configuration">The mapping.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown if <paramref name="configuration"/> contains an empty or missing <c>AdminRoleName</c>.
    /// The app must not start without a valid admin role name — there is no fallback.
    /// </exception>
    public DefaultSystemRoleConfiguration(
        SystemRoleMappingConfiguration configuration,
        ILogger<DefaultSystemRoleConfiguration>? logger)
        : this(() => configuration, logger)
    {
        _ = Current;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="DefaultSystemRoleConfiguration"/> over the read of a mapping, which is made the first time a name is asked for.
    /// </summary>
    /// <param name="read">Reads the mapping from where it is kept; it throws when it is not there, and that is not remembered.</param>
    /// <param name="logger">The logger.</param>
    public DefaultSystemRoleConfiguration(
        Func<SystemRoleMappingConfiguration> read,
        ILogger<DefaultSystemRoleConfiguration>? logger)
    {
        _read = read;
        _log = logger ?? NullLogger<DefaultSystemRoleConfiguration>.Instance;
    }

    /// <inheritdoc />
    public string AdminRoleName => Current.Admin;

    /// <inheritdoc />
    public string? OperatorRoleName => Current.Operator;

    /// <inheritdoc />
    public string? ViewerRoleName => Current.Viewer;

    /// <inheritdoc />
    public bool IsSystemRole(string roleName)
    {
        var names = Current;
        if (string.Equals(roleName, names.Admin, StringComparison.OrdinalIgnoreCase))
            return true;
        if (names.Operator is not null && string.Equals(roleName, names.Operator, StringComparison.OrdinalIgnoreCase))
            return true;
        if (names.Viewer is not null && string.Equals(roleName, names.Viewer, StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    /// <inheritdoc />
    public bool IsInRole(ClaimsPrincipal user, string roleName)
        => user.IsInRole(roleName);

    /// <inheritdoc />
    public bool IsPlatformAdmin(ClaimsPrincipal user)
        => user.IsInRole(Current.Admin)
           && string.Equals(user.FindFirst(ClaimDefinitions.globalTenant.Name)?.Value, "true", StringComparison.OrdinalIgnoreCase);

    private Names Current
    {
        get
        {
            if (_names is { } known)
                return known;

            return Load();
        }
    }

    private Names Load()
    {
        lock (_gate)
        {
            if (_names is { } known)
                return known;

            var cfg = _read();
            if (cfg.AdminRoleName is null || cfg.AdminRoleName.Trim().Length == 0)
            {
                SystemRoleConfigurationLog<DefaultSystemRoleConfiguration>.AdminRoleNameMissing(_log);
                throw new InvalidOperationException(
                    "SystemRoleMapping.AdminRoleName is required and must not be empty. " +
                    "Add the row to the authorization store; there is no default administrator role.");
            }

            var loaded = new Names(
                cfg.AdminRoleName,
                string.IsNullOrWhiteSpace(cfg.OperatorRoleName) ? null : cfg.OperatorRoleName,
                string.IsNullOrWhiteSpace(cfg.ViewerRoleName) ? null : cfg.ViewerRoleName);
            SystemRoleConfigurationLog<DefaultSystemRoleConfiguration>.Initialized(_log, loaded.Admin, loaded.Operator, loaded.Viewer);
            _names = loaded;
            return loaded;
        }
    }

    private sealed record Names(string Admin, string? Operator, string? Viewer);
}
