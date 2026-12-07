using System;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Decides whether a read may return a container's Privileged columns (FDW-8718). Every gateway that runs a query asks it before the query reaches a connection.
/// </summary>
/// <remarks>
/// A read asks for a Privileged column by stating <see cref="IQueryCommand.IncludePrivileged"/> or by projecting the column by name. It is admitted for the
/// explicit system context (the server acting as itself) and for a caller that holds the permission
/// <see cref="MainDataGatewayConfiguration.PrivilegedReadPermission"/> names, answered through <see cref="PermissionCoverage"/> like every other permission check.
/// A read that asks and finds the permission not configured is refused, never admitted: there is no default permission. A filter on a Privileged column asks for
/// nothing, since it selects nothing. A read that asks for nothing privileged is never checked.
/// </remarks>
public static class PrivilegedReads
{
    /// <summary>Says why <paramref name="command"/> may not read <paramref name="schema"/>'s privileged columns, or nothing when it may.</summary>
    /// <param name="command">The command about to run.</param>
    /// <param name="container">The container's name, for the message.</param>
    /// <param name="schema">The container's schema.</param>
    /// <param name="caller">The caller of the current flow, or <see langword="null"/> when none is established.</param>
    /// <param name="permission">The permission the data gateway names for a privileged read, or <see langword="null"/> when it names none.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal, or <see langword="null"/> when the read asks for nothing privileged or is admitted.</returns>
    public static IGenericMessage? Refusal(
        IGenericCommand command, string container, IContainerSchema schema, IAuthenticationContext? caller, string? permission, ILogger logger)
    {
        if (!Asks(command, schema))
            return null;

        if (caller is null)
            return PrivilegedReadLog.PrivilegedReadCallerNotIdentified(logger, container);

        if (caller.IsSystemContext)
            return null;

        if (string.IsNullOrWhiteSpace(permission))
            return PrivilegedReadLog.PrivilegedReadPermissionNotConfigured(logger, container);

        return PermissionCoverage.Covers(caller.Permissions, permission)
            ? null
            : PrivilegedReadLog.PrivilegedReadNotHeld(logger, caller.UserId, container, permission);
    }

    private static bool Asks(IGenericCommand command, IContainerSchema schema) =>
        command is IQueryCommand query
        && (query.IncludePrivileged || ProjectsPrivileged(query, schema));

    // An explicit projection wins over the include flags, so a projection naming a privileged column is a request for it.
    private static bool ProjectsPrivileged(IQueryCommand query, IContainerSchema schema) =>
        query.Projection is { Fields: { Count: > 0 } projected }
        && schema.Fields.Any(field => string.Equals(field.Role.Name, Fdw.Schema.DatumTypes.Privileged.Name, StringComparison.Ordinal)
            && projected.Any(column => string.Equals(column.PropertyName, field.Name, StringComparison.OrdinalIgnoreCase)));
}
