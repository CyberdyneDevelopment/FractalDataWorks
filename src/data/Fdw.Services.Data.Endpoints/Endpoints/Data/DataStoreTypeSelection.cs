using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Conventions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Chooses the data store type of a new data store from what its connection's kind offers.
/// </summary>
public static class DataStoreTypeSelection
{
    /// <summary>
    /// Gets the data store type a store has on a connection: the one the request states, or the kind's first when it states none. Asked when a store is
    /// created and when an abstract store is connected (FDW-8723).
    /// </summary>
    /// <param name="dataStoreName">The data store, for the refusal.</param>
    /// <param name="storeType">The data store type the request states, if any.</param>
    /// <param name="connectionImplementation">The connection's implementation name, which names its kind.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// The type name, or a failure naming the types the kind does offer. A kind that is not registered keeps the
    /// earlier behaviour: the store takes the connection's implementation name.
    /// </returns>
    public static IGenericResult<string> Select(string dataStoreName, string? storeType, string connectionImplementation, ILogger logger)
    {
        var kind = ConnectionTypes.ByName(connectionImplementation);
        if (kind == ConnectionTypes.NotFound)
        {
            return GenericResult<string>.Success(connectionImplementation);
        }

        var offered = kind.SupportedDataStoreTypes;
        var named = string.IsNullOrWhiteSpace(storeType)
            ? (offered.Count > 0 ? offered[0] : null)
            : offered.FirstOrDefault(n => string.Equals(n, storeType, StringComparison.OrdinalIgnoreCase));
        return named is not null
            ? GenericResult<string>.Success(named)
            : GenericResult<string>.Failure(DataStoreEndpointLog.StoreTypeNotAvailable(
                logger, dataStoreName, storeType ?? LogPlaceholders.None, connectionImplementation, string.Join(", ", offered)));
    }
}
