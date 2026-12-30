using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Logging;

/// <summary>
/// MessageLogging for settings that inherit and lock down the tenant and organization tree (FDW-1579).
/// EventId ranges: 12900-12901 (done), 22900-22902 (invalid input, 400), 32900-32901 (not found, 404), 42900 and 42902 (conflict, 409),
/// 72900-72901 (store failures, 502).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SETTINGS")]
public static partial class InheritedSettingsLog<T>
{
    /// <summary>Logs that a setting was set at a level.</summary>
    [MessageLogging(EventId = 12900, Level = LogLevel.Information, Message = "Setting '{settingName}' was set at the {level} level (locked: {locked})")]
    public static partial IGenericMessage SettingSet(ILogger<T> logger, string settingName, string level, bool locked);

    /// <summary>Logs that a lock was lifted.</summary>
    [MessageLogging(EventId = 12901, Level = LogLevel.Information, Message = "The lock on setting '{settingName}' held at the {level} level was lifted")]
    public static partial IGenericMessage LockLifted(ILogger<T> logger, string settingName, string level);

    /// <summary>Logs that an organization cannot lock a setting.</summary>
    [MessageLogging(EventId = 22900, Level = LogLevel.Warning, Message = "Setting '{settingName}' cannot be locked at the Organization level: no level lies below it")]
    public static partial IGenericMessage OrganizationCannotLock(ILogger<T> logger, string settingName);

    /// <summary>Logs that a scope does not name what its level needs.</summary>
    [MessageLogging(EventId = 22901, Level = LogLevel.Warning, Message = "A {level} scope was refused: it does not name its {what}")]
    public static partial IGenericMessage ScopeIncomplete(ILogger<T> logger, string level, string what);

    /// <summary>Logs that a value or a name the caller sent was refused by the setting's validation, so nothing was written.</summary>
    [MessageLogging(EventId = 22902, Level = LogLevel.Warning,
        Message = "{what} was refused: {reason}",
        ClientMessage = "{what} was refused: {reason}",
        TypeCode = new[] { 'I', 'N', 'H', 'E', 'R', 'I', 'T', 'E', 'D', 'S', 'E', 'T', 'T', 'I', 'N', 'G' })]
    public static partial IGenericMessage WriteRefused(ILogger<T> logger, string what, string? reason);

    /// <summary>Logs that the platform defines no such setting.</summary>
    [MessageLogging(EventId = 32900, Level = LogLevel.Warning, Message = "The platform defines no setting '{settingName}'")]
    public static partial IGenericMessage SettingNotFound(ILogger<T> logger, string settingName);

    /// <summary>Logs that a level holds no lock on a setting.</summary>
    [MessageLogging(EventId = 32901, Level = LogLevel.Warning, Message = "Setting '{settingName}' holds no lock at the {level} level")]
    public static partial IGenericMessage NotLocked(ILogger<T> logger, string settingName, string level);

    /// <summary>Logs that a setting is locked by a level above the one asked to set it.</summary>
    [MessageLogging(EventId = 42900, Level = LogLevel.Warning, Message = "Setting '{settingName}' was refused at the {level} level: it is locked at the {lockedAt} level")]
    public static partial IGenericMessage SettingLocked(ILogger<T> logger, string settingName, string level, string lockedAt);

    /// <summary>Logs that the platform's record of a setting is switched off, so no level's value of it can be read or changed (FDW-8356).</summary>
    [MessageLogging(EventId = 42902, Level = LogLevel.Warning,
        Message = "Setting '{settingName}' was refused: its platform record is switched off, so no value of it is in force",
        ClientMessage = "Setting '{settingName}' has a platform record that is switched off, so no value of it is in force. Make it active with PATCH /settings/server/{settingName} and isActive true, acting in the global tenant.")]
    public static partial IGenericMessage SettingSwitchedOff(ILogger<T> logger, string settingName);

    /// <summary>Logs that a read from the store failed.</summary>
    [MessageLogging(EventId = 72900, Level = LogLevel.Error, Message = "{what} could not be read: {reason}")]
    public static partial IGenericMessage ReadFailed(ILogger<T> logger, string what, string? reason);

    /// <summary>Logs that a write to the store failed.</summary>
    [MessageLogging(EventId = 72901, Level = LogLevel.Error, Message = "{what} could not be written: {reason}")]
    public static partial IGenericMessage WriteFailed(ILogger<T> logger, string what, string? reason);
}
