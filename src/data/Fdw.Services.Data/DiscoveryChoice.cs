using System.Linq;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// What a connection chose to discover with, and that its kind offers that option and that the option discovers (FDW-7988): the check a whole-store discovery
/// (<see cref="SchemaInformationService"/>) and a one-table lookup in a run both make, before each asks whether the kind performs what it needs.
/// </summary>
internal static class DiscoveryChoice
{
    /// <summary>Reads the connection's choice.</summary>
    /// <param name="connection">The connection's configuration.</param>
    /// <param name="logger">The logger each refusal is written to.</param>
    /// <returns>The connection's kind and option; a failure that says which of the four is missing, never an empty answer.</returns>
    internal static IGenericResult<(IConnectionType Type, ISchemaDiscoveryType Option)> Of(IConnectionImplementationConfiguration connection, ILogger logger)
    {
        var connectionType = ConnectionTypes.ByName(connection.Implementation);
        if (ReferenceEquals(connectionType, ConnectionTypes.NotFound))
            return Refuse(SchemaInformationLog.ConnectionTypeUnknown(logger, connection.Name, connection.Implementation));

        var option = SchemaDiscoveryTypes.ByName(connection.SchemaDiscovery);
        if (ReferenceEquals(option, SchemaDiscoveryTypes.NotFound))
            return Refuse(SchemaInformationLog.DiscoveryOptionUnknown(logger, connection.Name, connection.SchemaDiscovery));

        if (!connectionType.SupportedDiscoveryTypes.Contains(option))
            return Refuse(SchemaInformationLog.DiscoveryOptionNotOffered(logger, connection.Name, option.Name, connection.Implementation));

        if (!option.DiscoversSchema)
            return Refuse(SchemaInformationLog.ConnectionDoesNotDiscover(logger, connection.Name, option.Name));

        return GenericResult<(IConnectionType Type, ISchemaDiscoveryType Option)>.Success((connectionType, option));
    }

    private static IGenericResult<(IConnectionType Type, ISchemaDiscoveryType Option)> Refuse(IGenericMessage message)
        => GenericResult<(IConnectionType Type, ISchemaDiscoveryType Option)>.Failure(message);
}
