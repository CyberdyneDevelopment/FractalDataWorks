using System;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.DataStores;

/// <summary>
/// The connection a data store is reached through, or why it has none (FDW-8723): the one place a store's connection id is read before anything is
/// resolved through it.
/// </summary>
/// <remarks>
/// A store of an abstract type has no connection by design and is refused by name, <c>DataStoreNotConnected</c> (400), because it is planned and not
/// built yet. A store of any other type that has none is a broken row, refused as <c>DataStoreHasNoConnectionId</c> (61022) as before. Neither is
/// served: there is no default connection.
/// </remarks>
public static class DataStoreConnection
{
    /// <summary>Gets the connection a data store is reached through.</summary>
    /// <param name="dataStore">The store's name, for the refusal.</param>
    /// <param name="connectionId">The connection id its row states, if any.</param>
    /// <param name="implementation">The store type its row states.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The connection id, or the refusal.</returns>
    public static IGenericResult<Guid> Of(string dataStore, Guid? connectionId, string implementation, ILogger logger)
    {
        if (connectionId is { } id && id != Guid.Empty)
            return GenericResult<Guid>.Success(id);

        return DataStoreTypes.ByName(implementation).IsAbstract
            ? GenericResult<Guid>.Failure(DataServiceResultCodes.ByName("DataStoreNotConnected"), logger, ResultDetails.Create("dataStore", dataStore))
            : GenericResult<Guid>.Failure(DataGatewayLogger.DataStoreHasNoConnectionId(logger, dataStore));
    }

    /// <summary>Gets the connection a data store states, which an abstract store states none of: for a caller that shows a store rather than reaches it.</summary>
    /// <param name="dataStore">The store's name, for the refusal.</param>
    /// <param name="connectionId">The connection id its row states, if any.</param>
    /// <param name="implementation">The store type its row states.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The connection id; null for an abstract store that has none; a refusal for a store of any other type that has none.</returns>
    public static IGenericResult<Guid?> Stated(string dataStore, Guid? connectionId, string implementation, ILogger logger)
    {
        if (connectionId is null && DataStoreTypes.ByName(implementation).IsAbstract)
            return GenericResult<Guid?>.Success(null);

        var reached = Of(dataStore, connectionId, implementation, logger);
        return reached.IsFailure ? reached.ToNewResult<Guid?>() : GenericResult<Guid?>.Success(reached.Value);
    }
}
