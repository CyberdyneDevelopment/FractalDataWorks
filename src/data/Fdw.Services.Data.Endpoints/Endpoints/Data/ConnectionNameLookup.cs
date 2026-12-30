using System;
using System.Collections.Generic;
using Fdw.Services.Data.Endpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// The names of the connections one request may show, read once (see <see cref="ConnectionNames"/>).
/// </summary>
internal sealed class ConnectionNameLookup
{
    private readonly bool _mayReadConnections;
    private readonly IReadOnlyDictionary<Guid, string> _names;
    private readonly ILogger<ConnectionNames> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionNameLookup"/> class.</summary>
    /// <param name="mayReadConnections">Whether the caller passes the connections read policy.</param>
    /// <param name="names">The name of each connection the caller may see, by the connection's id.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionNameLookup(bool mayReadConnections, IReadOnlyDictionary<Guid, string> names, ILogger<ConnectionNames> logger)
    {
        _mayReadConnections = mayReadConnections;
        _names = names;
        _logger = logger;
    }

    /// <summary>Gets the name of a connection, or null when this caller may not see it.</summary>
    /// <param name="stated">The connection the data store states; null for an abstract store (FDW-8723).</param>
    /// <param name="dataStoreName">The data store, for the log.</param>
    /// <returns>The name; null when the store is abstract and has no connection (FDW-8723), the caller may not read connections or the row is not visible to them.</returns>
    public string? Of(Guid? stated, string dataStoreName)
    {
        if (stated is not { } connectionId)
            return null;

        if (!_mayReadConnections)
        {
            DataStoreEndpointLog<ConnectionNames>.ConnectionNameLeftOut(_logger, connectionId, dataStoreName, "the caller may not read connections");
            return null;
        }

        if (_names.TryGetValue(connectionId, out var name))
            return name;

        DataStoreEndpointLog<ConnectionNames>.ConnectionNameLeftOut(_logger, connectionId, dataStoreName, "the connection is not visible to the caller");
        return null;
    }
}
