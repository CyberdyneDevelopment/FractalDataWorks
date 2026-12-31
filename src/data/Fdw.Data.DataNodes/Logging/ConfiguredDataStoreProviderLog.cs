using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// Source-generated logging methods for <see cref="Fdw.Services.Data.ConfiguredDataStoreProvider"/>.
/// </summary>
/// <remarks>
/// Why: <see cref="Fdw.Services.Data.ConfiguredDataStoreProvider"/> is the pure, gateway-free provider
/// that lives in <c>Fdw.Data.DataNodes</c> alongside <c>DataStoreLoaderLog</c> — it cannot reuse
/// <c>DataStoreProviderLog</c> (that class stays in <c>Fdw.Services.Data</c>, the server-side package).
/// EventIds allocated fresh, clear of every EventId already used under the "DATA" TypeCode across both
/// packages (verified 2026-07-11: DATA cat1 max 11266, cat2 max 21009, cat3 max 31041, cat7 max 71049).
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class ConfiguredDataStoreProviderLog<T>
{
    // ============================================================
    // Trace entry points (cat 1: Info/Debug/Trace) — 11300-11304
    // ============================================================

    /// <summary>Traces entry into <c>ConfiguredDataStoreProvider.Get(string)</c>.</summary>
    [MessageLogging(EventId = 11300, Level = LogLevel.Trace,
        Message = "[ConfiguredDataStoreProvider] Entering Get for DataStore '{name}'")]
    public static partial IGenericMessage TraceGetByNameEntry(ILogger<T> logger, string name);

    /// <summary>Traces entry into <c>ConfiguredDataStoreProvider.Get(Guid)</c>.</summary>
    [MessageLogging(EventId = 11301, Level = LogLevel.Trace,
        Message = "[ConfiguredDataStoreProvider] Entering Get for DataStore Id '{id}'")]
    public static partial IGenericMessage TraceGetByIdEntry(ILogger<T> logger, Guid id);

    /// <summary>Traces entry into <c>ConfiguredDataStoreProvider.Get()</c> (all DataStores).</summary>
    [MessageLogging(EventId = 11302, Level = LogLevel.Trace,
        Message = "[ConfiguredDataStoreProvider] Entering Get (all DataStores)")]
    public static partial IGenericMessage TraceGetAllEntry(ILogger<T> logger);

    /// <summary>Traces entry into the DataPath dot-walk overload.</summary>
    [MessageLogging(EventId = 11303, Level = LogLevel.Trace,
        Message = "[ConfiguredDataStoreProvider] Entering Get for DataStore '{dataStoreName}', Path '{pathName}'")]
    public static partial IGenericMessage TraceGetPathEntry(ILogger<T> logger, string dataStoreName, string pathName);

    /// <summary>Traces entry into the DataContainer dot-walk overload.</summary>
    [MessageLogging(EventId = 11304, Level = LogLevel.Trace,
        Message = "[ConfiguredDataStoreProvider] Entering Get for DataStore '{dataStoreName}', Path '{pathName}', Container '{containerName}'")]
    public static partial IGenericMessage TraceGetContainerEntry(ILogger<T> logger, string dataStoreName, string pathName, string containerName);

    // ============================================================
    // Success (cat 1) — 11305-11306
    // ============================================================

    /// <summary>Logs when a DataStore is built from its resolved configuration.</summary>
    [MessageLogging(EventId = 11305, Level = LogLevel.Information,
        Message = "[ConfiguredDataStoreProvider] Built DataStore '{dataStoreName}' from configuration using store type '{storeType}'")]
    public static partial IGenericMessage StoreBuilt(ILogger<T> logger, string dataStoreName, string storeType);

    /// <summary>Logs when all DataStores are retrieved.</summary>
    [MessageLogging(EventId = 11306, Level = LogLevel.Information,
        Message = "[ConfiguredDataStoreProvider] Retrieved {count} DataStores")]
    public static partial IGenericMessage AllStoresRetrieved(ILogger<T> logger, int count);

    // ============================================================
    // Validation (cat 2) — 21050
    // ============================================================

    /// <summary>Logs that the other data stores of a store's connection were read for a build (FDW-9967).</summary>
    [MessageLogging(EventId = 11318, Level = LogLevel.Trace,
        Message = "Data store '{name}' is built with {count} other data store(s) of its connection {connectionId}")]
    public static partial IGenericMessage ConnectionStoresRead(ILogger<T> logger, string name, System.Guid connectionId, int count);

    /// <summary>Logs that a data store of a connection was deleted between the list of the connection's stores and its own read, so it is left out (FDW-10105).</summary>
    [MessageLogging(EventId = 11319, Level = LogLevel.Debug,
        Message = "Data store '{goneName}' of connection {connectionId} was gone when it was read, so data store '{name}' is built without it")]
    public static partial IGenericMessage ConnectionStoreGone(ILogger<T> logger, string goneName, System.Guid connectionId, string name);

    /// <summary>Returns a message indicating the DataStore name is required.</summary>
    [MessageLogging(EventId = 21050, Level = LogLevel.Error,
        Message = "[ConfiguredDataStoreProvider] DataStore name is required")]
    public static partial IGenericMessage StoreNameRequired(ILogger<T> logger);

    // ============================================================
    // Missing / NotFound (cat 3) — 31100-31101
    // ============================================================

    /// <summary>Logs when a DataStore configuration is not found by name.</summary>
    [MessageLogging(EventId = 31100, Level = LogLevel.Warning,
        Message = "[ConfiguredDataStoreProvider] DataStore '{name}' not found")]
    public static partial IGenericMessage StoreNotFound(ILogger<T> logger, string name);

    /// <summary>Logs when a DataStore configuration is not found by Id.</summary>
    [MessageLogging(EventId = 31101, Level = LogLevel.Warning,
        Message = "[ConfiguredDataStoreProvider] DataStore with Id '{id}' not found")]
    public static partial IGenericMessage StoreByIdNotFound(ILogger<T> logger, Guid id);

    /// <summary>Logs when a DataStore is omitted from the Get() aggregate because its build failed.</summary>
    [MessageLogging(EventId = 31102, Level = LogLevel.Warning,
        Message = "[ConfiguredDataStoreProvider] DataStore '{name}' failed to build and was omitted from the retrieved list")]
    public static partial IGenericMessage StoreSkippedInLoad(ILogger<T> logger, string name);

    // ============================================================
    // Configuration (cat 6) — 61090
    // ============================================================

    /// <summary>Logs when the row of a DataStore read by its Id is there but carries no name, so the store cannot be built or looked up.</summary>
    [MessageLogging(EventId = 61090, Level = LogLevel.Error,
        Message = "[ConfiguredDataStoreProvider] The DataStore row with Id '{id}' has no name and cannot be used")]
    public static partial IGenericMessage StoreRowHasNoName(ILogger<T> logger, Guid id);

    // ============================================================
    // Dependency (cat 7) — 71100
    // ============================================================

    /// <summary>Logs when the configuration provider fails to return all DataStore configurations.</summary>
    [MessageLogging(EventId = 71100, Level = LogLevel.Error,
        Message = "[ConfiguredDataStoreProvider] Failed to load all DataStore configurations from the configuration provider")]
    public static partial IGenericMessage LoadAllFailed(ILogger<T> logger);

    /// <summary>The message of a load of all stores that stopped on a store it could not read (FDW-10477).</summary>
    [MessageLogging(EventId = 71101, Level = LogLevel.Error,
        Message = "[ConfiguredDataStoreProvider] DataStore '{name}' cannot be read, so the data stores cannot be listed: {reason}",
        ClientMessage = "Data store '{name}' cannot be read, so the data stores cannot be listed.",
        TypeCode = new[] { 'C', 'O', 'N', 'F', 'I', 'G', 'D', 'A', 'T', 'A', 'S', 'T', 'O', 'R', 'E' })]
    public static partial IGenericMessage StoreUnreadableInLoad(ILogger<T> logger, string name, string reason);
}
