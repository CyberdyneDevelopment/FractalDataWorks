using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>Messages of a pipeline run's use of a table that is not a recorded container of its data store (FDW-7988).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("UNRECORDED")]
public static partial class UnrecordedContainerLog<T>
{
    /// <summary>Logs that a run looked a table up on its store's connection and holds it for that run only.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Information,
        Message = "Run {executionId} looked up container '{containerName}' in path '{pathName}' of data store '{dataStoreName}' on the store's connection; it is not recorded and is held for this run only")]
    public static partial IGenericMessage LookedUp(ILogger<T> logger, Guid executionId, string containerName, string pathName, string dataStoreName);

    /// <summary>Logs that the setting keeps a run to recorded containers, so a container that is not recorded was not looked up.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Information,
        Message = "Container '{containerName}' in path '{pathName}' of data store '{dataStoreName}' is not looked up: the setting '{settingName}' keeps a run to recorded containers")]
    public static partial IGenericMessage RefusedBySetting(ILogger<T> logger, string containerName, string pathName, string dataStoreName, string settingName);

    /// <summary>Logs that the store's connection holds no such table that its login can see.</summary>
    [MessageLogging(EventId = 31003, Level = LogLevel.Error,
        Message = "Container '{containerName}' in path '{pathName}' of data store '{dataStoreName}' is not recorded, and the store's connection holds no table '{pathValue}'.'{containerName}' that its login can see. A step that creates it must run first, or the login may lack the right to see the table in the catalog")]
    public static partial IGenericMessage NotInStore(ILogger<T> logger, string containerName, string pathName, string dataStoreName, string pathValue);

    /// <summary>Logs that the connection's kind cannot look one table up.</summary>
    [MessageLogging(EventId = 61004, Level = LogLevel.Error,
        Message = "Container '{containerName}' of data store '{dataStoreName}' is not recorded, and connection '{connectionName}' of kind '{connectionType}' cannot look one table up (it does not implement ISingleContainerDiscovery); record the container, or use a connection kind that can")]
    public static partial IGenericMessage KindCannotLookUp(ILogger<T> logger, string containerName, string dataStoreName, string connectionName, string connectionType);

    /// <summary>Logs that no policy for the setting is registered, so whether a run may use a table that is not recorded is not known.</summary>
    [MessageLogging(EventId = 91005, Level = LogLevel.Error,
        Message = "Whether a run may use container '{containerName}' of data store '{dataStoreName}', which is not recorded, is not known: no IUnrecordedContainerPolicy is registered on this host (the settings service type registers it)")]
    public static partial IGenericMessage PolicyMissing(ILogger<T> logger, string containerName, string dataStoreName);

    /// <summary>Logs that the connection of the store could not be read.</summary>
    [MessageLogging(EventId = 71006, Level = LogLevel.Error,
        Message = "The connection of data store '{dataStoreName}' could not be read to look up container '{containerName}': {reason}")]
    public static partial IGenericMessage ConnectionNotRead(ILogger<T> logger, string dataStoreName, string containerName, string reason);

    /// <summary>Logs that the store, read again to build the container, no longer holds the path.</summary>
    [MessageLogging(EventId = 31007, Level = LogLevel.Error,
        Message = "Path '{pathName}' of data store '{dataStoreName}' was not found when container '{containerName}' was built for the run", ClientMessage = "Path '{pathName}' of data store '{dataStoreName}' was not found.")]
    public static partial IGenericMessage PathNotRead(ILogger<T> logger, string pathName, string dataStoreName, string containerName);

    /// <summary>Logs the judgment of a container the caller's recorded read did not find.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Debug,
        Message = "Container '{containerName}' in path '{pathName}' of data store '{dataStoreName}' was judged: {standing}")]
    public static partial IGenericMessage Judged(ILogger<T> logger, string containerName, string pathName, string dataStoreName, string standing);
}
