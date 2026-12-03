using System;
using System.Collections.Generic;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>
/// The discovered schema for a connection: the DataStore and its full hierarchy of
/// DataPaths (schemas) → DataContainers (tables/views) → DataContainerFields (columns).
/// </summary>
/// <remarks>
/// This is the read model returned by <see cref="ISchemaInformationService"/>.
/// It wraps the persisted <see cref="DataStoreImplementationConfiguration"/> and its nested collections
/// so callers receive one coherent snapshot without needing to query multiple providers.
/// </remarks>
public sealed class SchemaInformation
{
    /// <summary>
    /// Gets the DataStore configuration that this schema belongs to.
    /// </summary>
    public IDataStoreImplementationConfiguration DataStore { get; }

    /// <summary>
    /// Gets the DataPaths (schemas) within the DataStore, each containing their containers and fields.
    /// </summary>
    public IReadOnlyList<DataPathConfiguration> Paths { get; }

    /// <summary>
    /// Gets the connection ID that this DataStore was discovered from.
    /// </summary>
    public Guid ConnectionId { get; }

    /// <summary>
    /// Gets the timestamp of the last successful schema discovery.
    /// </summary>
    public DateTimeOffset? LastDiscoveredAt => DataStore.LastDiscoveredAt;

    /// <summary>
    /// Initializes a new instance of <see cref="SchemaInformation"/>.
    /// </summary>
    /// <param name="dataStore">The DataStore configuration including nested paths and containers.</param>
    /// <param name="connectionId">The connection the store was found for or discovered from; given, because an abstract store states none (FDW-8723).</param>
    public SchemaInformation(IDataStoreImplementationConfiguration dataStore, Guid connectionId)
    {
        DataStore = dataStore;
        ConnectionId = connectionId;
        Paths = dataStore.Paths;
    }
}
