using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Logging;

/// <summary>
/// High-performance MessageLogging for settings service operations.
/// EventId range: 7000-7099
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SETTINGS")]
public static partial class SettingsLog<T>
{
    /// <summary>
    /// Logs when a setting is resolved at server level.
    /// </summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Trace,
        Message = "Setting '{settingName}' resolved at server level with value '{settingValue}'")]
    public static partial IGenericMessage SettingResolvedAtServerLevel(
        ILogger<T> logger,
        string settingName,
        string settingValue);

    /// <summary>
    /// Logs when a setting is overridden at tenant level.
    /// </summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Trace,
        Message = "Setting '{settingName}' overridden at tenant level for tenant '{tenantId}'")]
    public static partial IGenericMessage SettingOverriddenAtTenantLevel(
        ILogger<T> logger,
        string settingName,
        string tenantId);

    /// <summary>
    /// Logs when a setting is overridden at role level.
    /// </summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Trace,
        Message = "Setting '{settingName}' overridden at role level for role '{roleName}' in tenant '{tenantId}'")]
    public static partial IGenericMessage SettingOverriddenAtRoleLevel(
        ILogger<T> logger,
        string settingName,
        string roleName,
        string tenantId);

    /// <summary>
    /// Logs when a server setting is not found.
    /// </summary>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning,
        Message = "Server setting '{settingName}' not found")]
    public static partial IGenericMessage ServerSettingNotFound(
        ILogger<T> logger,
        string settingName);

    /// <summary>
    /// Logs when a setting value is clamped to the minimum bound.
    /// </summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information,
        Message = "Setting '{settingName}' value '{rawValue}' clamped to minimum '{clampedValue}' (min: {minValue})")]
    public static partial IGenericMessage SettingClampedToMin(
        ILogger<T> logger,
        string settingName,
        string rawValue,
        string clampedValue,
        string minValue);

    /// <summary>
    /// Logs when a setting value is clamped to the maximum bound.
    /// </summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information,
        Message = "Setting '{settingName}' value '{rawValue}' clamped to maximum '{clampedValue}' (max: {maxValue})")]
    public static partial IGenericMessage SettingClampedToMax(
        ILogger<T> logger,
        string settingName,
        string rawValue,
        string clampedValue,
        string maxValue);

    /// <summary>
    /// Logs when type conversion fails for a setting value.
    /// </summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error,
        Message = "Failed to convert setting '{settingName}' value '{settingValue}' to type '{targetType}'")]
    public static partial IGenericMessage SettingConversionFailed(
        ILogger<T> logger,
        string settingName,
        string settingValue,
        string targetType);

    /// <summary>
    /// Logs when a setting is not active.
    /// </summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Debug,
        Message = "Setting '{settingName}' is not active, skipping")]
    public static partial IGenericMessage SettingNotActive(
        ILogger<T> logger,
        string settingName);

    /// <summary>
    /// Logs when type conversion fails for a setting value due to an exception.
    /// </summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error,
        Message = "Failed to convert setting '{settingName}' value '{settingValue}' to type '{targetType}': {error}")]
    public static partial IGenericMessage SettingConversionException(
        ILogger<T> logger,
        Exception exception,
        string settingName,
        string settingValue,
        string targetType,
        string error);

    /// <summary>Logs that a setting's record is there and its value row is not, so what it states cannot be read and nothing stands in for it (FDW-8119).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="recordName">The record's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60389, Level = LogLevel.Error,
        Message = "The setting record '{recordName}' has no value row, so what it states cannot be read and no value is assumed; mend or remove the record",
        ClientMessage = "A setting could not be read: its record has no value.")]
    public static partial IGenericMessage SettingRecordWithoutValue(ILogger<T> logger, string recordName);

    /// <summary>Logs a read of many settings at once that failed, so they are read one by one.</summary>
    [MessageLogging(EventId = 71350, Level = LogLevel.Warning,
        Message = "{count} settings could not be read together, so they are read one by one: {reason}")]
    public static partial IGenericMessage SettingsNotReadTogether(ILogger<T> logger, int count, string reason);

    /// <summary>
    /// Logs that a data store declares part of what the inherited settings read (FDW-8233): they read the server, tenant and organization settings
    /// together, so a store that declares any tenant or organization settings container declares all six; the host does not start.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="dataStore">The data store.</param>
    /// <param name="declared">The tenant and organization settings containers the store declares, which bring the check in.</param>
    /// <param name="missing">The containers the store does not declare.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60386, Level = LogLevel.Critical,
        Message = "The data store '{dataStore}' declares {declared} and does not declare {missing}: the inherited settings read the server, tenant and organization settings together, so declare all six containers in that store's schema file, or none of the tenant and organization ones on a host that reads no inherited settings; the host does not start",
        ClientMessage = "The host's schema declares only part of the settings the inherited settings read, so the host does not start")]
    public static partial IGenericMessage InheritedSettingsIncomplete(ILogger<T> logger, string dataStore, string declared, string missing);

    /// <summary>Logs that the configuration gateway provider answered no gateway for a store the settings live in, so the start check could not read it (FDW-8233); the host does not start.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="dataStore">The data store.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60387, Level = LogLevel.Critical,
        Message = "The configuration gateway provider answered no gateway for the data store '{dataStore}', where the settings live, so what it declares of the inherited settings could not be checked; the host does not start",
        ClientMessage = "The host could not read the store its settings live in, so it does not start")]
    public static partial IGenericMessage InheritedSettingsStoreUnanswered(ILogger<T> logger, string dataStore);

    /// <summary>
    /// Logs that a server setting write was refused because the caller does not act in the global tenant (FDW-8232): a server setting is in force for
    /// the whole server, so it is written only from the global tenant (or by a system context that works for no tenant).
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="setting">The setting, or the id of the member being removed.</param>
    /// <param name="tenant">The tenant the caller acts in, or a placeholder when it acts in none.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 102950, Level = LogLevel.Warning,
        Message = "The server setting '{setting}' was not written: a server setting is in force for the whole server and is written only while acting in the global tenant, and the caller acts in tenant '{tenant}'",
        ClientMessage = "A server setting is written only while acting in the global tenant; a tenant's own value is set at the tenant level instead (PATCH /tenants/<tenant>/settings/<setting>)")]
    public static partial IGenericMessage ServerSettingWriteNotGlobal(ILogger<T> logger, string setting, string tenant);

    /// <summary>
    /// Logs that a caller who does not administer the platform wrote a server setting only a platform administrator writes (FDW-8429): the write is
    /// refused.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="setting">The setting.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 102951, Level = LogLevel.Warning,
        Message = "The server setting '{setting}' was not written: only a platform administrator writes it (the host's administrator role while acting in the global tenant)",
        ClientMessage = "Only a platform administrator writes this server setting")]
    public static partial IGenericMessage ServerSettingWriteNotPlatformAdministrator(ILogger<T> logger, string setting);

    /// <summary>
    /// Logs that a write or a removal would have left a setting the platform refuses to work without switched off, blank or missing (FDW-10803): nothing is written.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="setting">The setting.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 22963, Level = LogLevel.Warning,
        Message = "The server setting '{setting}' was not written: the platform requires it, so it stays active and has a value",
        ClientMessage = "The platform requires the setting '{setting}', so it cannot be switched off, blanked or removed; send a value and isActive true")]
    public static partial IGenericMessage RequiredServerSettingNotInForce(ILogger<T> logger, string setting);

    /// <summary>Logs that the server setting provider was built without the authentication accessor, so it cannot tell who writes a server setting (FDW-8232).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="setting">The setting, or the id of the member being removed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60388, Level = LogLevel.Error,
        Message = "The server setting '{setting}' was not written: the server setting provider was built without an IAuthenticationContextAccessor, so who writes it cannot be judged; build the provider with the accessor",
        ClientMessage = "The server setting could not be written: the host cannot tell who is writing it")]
    public static partial IGenericMessage ServerSettingWriterUnknown(ILogger<T> logger, string setting);
}
