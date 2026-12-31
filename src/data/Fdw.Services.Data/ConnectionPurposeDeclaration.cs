using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>Reads the host's <c>ConnectionPurposes</c> declaration (FDW-10425).</summary>
/// <remarks>
/// A host does not start when it lists a connection its file does not declare, or the connection that plays the Auth role: that one holds sign-in data,
/// which no grant may reach.
/// </remarks>
public static class ConnectionPurposeDeclaration
{
    /// <summary>Checks the purposes <paramref name="schema"/> declares.</summary>
    /// <param name="schema">The host's bound <c>configurationSchema.json</c>.</param>
    /// <param name="hostName">The host that is starting.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or one message for each connection that is listed wrongly.</returns>
    [ReturnsResultCodeRange(61151, 61152)]
    public static Result Check<TOwner>(ConfigurationSchema schema, string hostName, ILogger<TOwner> logger)
    {
        if (schema.ConnectionPurposes?.DocumentRecords is not { } listed)
            return Result.Succeeded();

        var refusals = new List<IGenericMessage>();
        foreach (var connectionName in listed)
        {
            if (!Declares(schema, connectionName))
                refusals.Add(ConnectionPurposeDeclarationLog<TOwner>.UndeclaredConnection(logger, hostName, connectionName));
            else if (string.Equals(schema.ConnectionRoles?.Auth, connectionName, StringComparison.OrdinalIgnoreCase))
                refusals.Add(ConnectionPurposeDeclarationLog<TOwner>.AuthConnection(logger, hostName, connectionName));
        }

        return refusals.Count > 0 ? Failure.From(refusals) : Result.Succeeded();
    }

    /// <summary>Whether the file declares a connection of this name.</summary>
    /// <param name="schema">The host's schema.</param>
    /// <param name="connectionName">The connection's name.</param>
    /// <returns>True when it does.</returns>
    internal static bool Declares(ConfigurationSchema schema, string? connectionName)
        => schema.Connections.Any(connection => string.Equals(connection.Name, connectionName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the file lists a connection for document records.</summary>
    /// <param name="schema">The host's schema.</param>
    /// <param name="connectionName">The connection's name.</param>
    /// <returns>True when it does; false when the file lists none.</returns>
    internal static bool ServesDocumentRecords(ConfigurationSchema schema, string connectionName)
        => schema.ConnectionPurposes?.DocumentRecords is { } listed && listed.Contains(connectionName, StringComparer.OrdinalIgnoreCase);
}
