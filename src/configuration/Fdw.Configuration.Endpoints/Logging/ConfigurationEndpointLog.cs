using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Configuration.Endpoints.Logging;

/// <summary>
/// MessageLogging for configuration instance endpoint operations.
/// EventId range: 4140-4160
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS2")]
public static partial class ConfigurationEndpointLog<T>
{
    /// <summary>Logs listing configuration instances with the specified filter.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Trace,
        Message = "Listing configuration instances with filter '{filter}'")]
    public static partial IGenericMessage ListingInstances(ILogger<T> logger, string filter);

    /// <summary>Logs the count of configuration instances retrieved.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Information,
        Message = "Retrieved {count} configuration instances")]
    public static partial IGenericMessage InstancesRetrieved(ILogger<T> logger, int count);

    /// <summary>Logs a container whose instances could not be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="category">The container's category.</param>
    /// <param name="containerName">The container.</param>
    /// <param name="reason">The reason.</param>
    /// <returns>The logged message.</returns>
    [MessageLogging(EventId = 71004, Level = LogLevel.Error,
        Message = "The configuration instances of '{category}.{containerName}' could not be read: {reason}")]
    public static partial IGenericMessage ContainerNotRead(ILogger<T> logger, string category, string containerName, string reason);

    /// <summary>Logs a table query failure during a configuration operation.</summary>
    [MessageLogging(EventId = 71000, Level = LogLevel.Warning,
        Message = "Table query failed for '{tableName}' during '{operation}'")]
    public static partial IGenericMessage TableQueryFailed(ILogger<T> logger, Exception ex, string tableName, string operation);

    /// <summary>Logs getting a configuration instance by name and category.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Trace,
        Message = "Getting configuration instance '{name}' in category '{category}'")]
    public static partial IGenericMessage GettingInstance(ILogger<T> logger, string category, string name);

    /// <summary>Logs when no configuration types are found for a category.</summary>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning,
        Message = "No configuration types found for category '{category}'")]
    public static partial IGenericMessage NoCategoryTypes(ILogger<T> logger, string category);

    /// <summary>Logs when a configuration instance is not found.</summary>
    [MessageLogging(EventId = 31001, Level = LogLevel.Warning,
        Message = "Configuration instance '{name}' not found in category '{category}'")]
    public static partial IGenericMessage InstanceNotFound(ILogger<T> logger, string name, string category);

    /// <summary>Logs creating a configuration instance.</summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information,
        Message = "Creating configuration instance '{name}' of type '{serviceType}' in category '{category}'")]
    public static partial IGenericMessage CreatingInstance(ILogger<T> logger, string category, string serviceType, string name);

    /// <summary>Logs when a configuration type is not found for a category and service type.</summary>
    [MessageLogging(EventId = 31002, Level = LogLevel.Warning,
        Message = "Configuration type not found for category '{category}' service type '{serviceType}'")]
    public static partial IGenericMessage TypeNotFound(ILogger<T> logger, string category, string serviceType);

    /// <summary>Logs when a configuration instance already exists.</summary>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning,
        Message = "Configuration instance '{name}' already exists")]
    public static partial IGenericMessage InstanceAlreadyExists(ILogger<T> logger, string name);

    /// <summary>Logs a failure to create a configuration instance.</summary>
    [MessageLogging(EventId = 71001, Level = LogLevel.Error,
        Message = "Failed to create configuration instance: {error}")]
    public static partial IGenericMessage CreateFailed(ILogger<T> logger, string error);

    /// <summary>Logs successful creation of a configuration instance.</summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Information,
        Message = "Configuration instance created successfully")]
    public static partial IGenericMessage InstanceCreated(ILogger<T> logger);

    /// <summary>Logs updating a configuration instance.</summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Information,
        Message = "Updating configuration instance '{name}' in category '{category}'")]
    public static partial IGenericMessage UpdatingInstance(ILogger<T> logger, string category, string name);

    /// <summary>Logs a failure to update a configuration instance.</summary>
    [MessageLogging(EventId = 71002, Level = LogLevel.Error,
        Message = "Failed to update configuration instance: {error}")]
    public static partial IGenericMessage UpdateFailed(ILogger<T> logger, string error);

    /// <summary>Logs successful update of a configuration instance.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information,
        Message = "Configuration instance updated successfully")]
    public static partial IGenericMessage InstanceUpdated(ILogger<T> logger);

    /// <summary>Logs deleting a configuration instance.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information,
        Message = "Deleting configuration instance '{name}' in category '{category}'")]
    public static partial IGenericMessage DeletingInstance(ILogger<T> logger, string category, string name);

    /// <summary>Logs a failure to delete a configuration instance.</summary>
    [MessageLogging(EventId = 71003, Level = LogLevel.Error,
        Message = "Failed to delete configuration instance: {error}")]
    public static partial IGenericMessage DeleteFailed(ILogger<T> logger, string error);

    /// <summary>Logs successful deletion of a configuration instance.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information,
        Message = "Configuration instance deleted successfully")]
    public static partial IGenericMessage InstanceDeleted(ILogger<T> logger);

    /// <summary>Logs when a configuration instance is not found by name.</summary>
    [MessageLogging(EventId = 31003, Level = LogLevel.Warning,
        Message = "Configuration instance '{name}' not found")]
    public static partial IGenericMessage InstanceNotFoundByName(ILogger<T> logger, string name);

    /// <summary>Logs a stored configuration row that lacks a column every instance has, so it cannot be returned.</summary>
    [MessageLogging(EventId = 91004, Level = LogLevel.Error,
        Message = "Configuration instance '{name}' in '{tableName}' has no valid '{column}' column; the row cannot be returned")]
    public static partial IGenericMessage InstanceRowIncomplete(ILogger<T> logger, string name, string tableName, string column);

    /// <summary>Logs that the request failed: An error occurred while retrieving the configuration instance.</summary>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error, Message = "An error occurred while retrieving the configuration instance", ClientMessage = "An error occurred while retrieving the configuration instance")]
    public static partial IGenericMessage GetConfigurationInstanceFaulted(ILogger<T> logger);

    /// <summary>Logs that the request failed: An error occurred while retrieving configuration instances.</summary>
    [MessageLogging(EventId = 90002, Level = LogLevel.Error, Message = "An error occurred while retrieving configuration instances", ClientMessage = "An error occurred while retrieving configuration instances")]
    public static partial IGenericMessage ListConfigurationInstancesFaulted(ILogger<T> logger);

    /// <summary>Logs that Configuration instance was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 31004, Level = LogLevel.Warning, Message = "Configuration instance was not found, or is not visible to the caller", ClientMessage = "Configuration instance was not found")]
    public static partial IGenericMessage GetConfigurationInstanceNotFound(ILogger<T> logger);

    /// <summary>Logs that Configuration instance was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 31005, Level = LogLevel.Warning, Message = "Configuration instance was not found, or is not visible to the caller", ClientMessage = "Configuration instance was not found")]
    public static partial IGenericMessage GetConfigurationInstanceNotFound2(ILogger<T> logger);

    /// <summary>Logs a container marked as holding configuration instances that cannot hold them.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="category">The container's category.</param>
    /// <param name="containerName">The container.</param>
    /// <param name="reason">The reason.</param>
    /// <returns>The logged message.</returns>
    [MessageLogging(EventId = 61001, Level = LogLevel.Error,
        Message = "Container '{category}.{containerName}' is marked HoldsConfigurationInstances in configurationSchema.json, but {reason}. Correct the container or remove the mark",
        ClientMessage = "The host's configuration schema is not valid")]
    public static partial IGenericMessage InstanceContainerMisdeclared(ILogger<T> logger, string category, string containerName, string reason);

    /// <summary>Logs a category that has no container marked as holding configuration instances.</summary>
    [MessageLogging(EventId = 31006, Level = LogLevel.Warning,
        Message = "Category '{category}' has no container of the platform store that is marked HoldsConfigurationInstances",
        ClientMessage = "Configuration instance was not found")]
    public static partial IGenericMessage CategoryHasNoInstanceContainer(ILogger<T> logger, string category);

    /// <summary>Logs an instance whose values are not returned because its container declares no configuration type to say which of them are secret (FDW-4644).</summary>
    [MessageLogging(EventId = 61000, Level = LogLevel.Error,
        Message = "Container '{category}.{containerName}' declares no configuration type, so nothing says which of its values are secret; its values are not returned",
        ClientMessage = "This configuration instance's values cannot be shown: its configuration type is not declared")]
    public static partial IGenericMessage InstanceTypeNotDeclared(ILogger<T> logger, string category, string containerName);
}
