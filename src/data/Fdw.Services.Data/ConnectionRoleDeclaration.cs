using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Reads the host's <c>ConnectionRoles</c> declaration and records it in <see cref="PlatformConnection"/>,
/// <see cref="ServerConnection"/> and <see cref="AuthConnection"/>.
/// </summary>
/// <remarks>
/// The one writer of those holders. A host that leaves a required role out, or names a connection its own schema does not
/// declare, does not start: the failure names the host and the declaration that is missing. Nothing here supplies a name
/// the host did not.
/// </remarks>
public static class ConnectionRoleDeclaration
{
    /// <summary>Records the roles <paramref name="schema"/> declares.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="schema">The host's bound <c>configurationSchema.json</c>.</param>
    /// <param name="hostName">The host that is starting, named in every failure.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>A success result once the platform and server roles (and the auth role, when declared) are recorded; otherwise the first failure.</returns>
    [ReturnsResultCodeRange(61041, 61044)]
    public static Result Declare<TOwner>(ConfigurationSchema schema, string hostName, ILogger<TOwner> logger)
    {
        var roles = schema.ConnectionRoles;
        if (roles is null)
            return Failure.From(ConnectionRoleDeclarationLog<TOwner>.RolesNotDeclared(logger, hostName));

        var platform = DeclareRole(schema, hostName, "Platform", roles.Platform, PlatformConnection.Declare, true, logger);
        if (!platform.IsSuccess)
            return platform;

        var server = DeclareRole(schema, hostName, "Server", roles.Server, ServerConnection.Declare, true, logger);
        if (!server.IsSuccess)
            return server;

        var auth = DeclareRole(schema, hostName, "Auth", roles.Auth, AuthConnection.Declare, false, logger);
        if (!auth.IsSuccess)
            return auth;

        ConnectionRoleDeclarationLog<TOwner>.RolesDeclared(logger, hostName, PlatformConnection.Name, ServerConnection.Name);
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(61042, 61044)]
    private static Result DeclareRole<TOwner>(
        ConfigurationSchema schema,
        string hostName,
        string role,
        string? connectionName,
        Func<string, bool> record,
        bool required,
        ILogger<TOwner> logger)
    {
        if (connectionName is null || string.IsNullOrWhiteSpace(connectionName))
            return required
                ? Failure.From(ConnectionRoleDeclarationLog<TOwner>.RoleNotDeclared(logger, hostName, role))
                : Result.Succeeded();

        if (!schema.Connections.Any(connection => string.Equals(connection.Name, connectionName, StringComparison.OrdinalIgnoreCase)))
            return Failure.From(ConnectionRoleDeclarationLog<TOwner>.RoleNamesUndeclaredConnection(logger, hostName, role, connectionName));

        return record(connectionName)
            ? Result.Succeeded()
            : Failure.From(ConnectionRoleDeclarationLog<TOwner>.RoleAlreadyDeclaredDifferently(logger, hostName, role, connectionName));
    }
}
