using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Logging;

/// <summary>
/// Structured log messages for the refusal of the settings of a notification (FDW-2931). Each is a validation refusal (category 2)
/// whose client message names the setting.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("NOTIFICATION")]
public static partial class NotificationSettingLog<T>
{
    /// <summary>Refuses a setting the notification type does not have.</summary>
    [MessageLogging(
        EventId = 21030,
        Level = LogLevel.Warning,
        Message = "Setting '{setting}' is not a setting of the {type} notification type",
        ClientMessage = "Setting '{setting}' is not a setting of the {type} notification type")]
    public static partial IGenericMessage SettingUnknown(ILogger<T> logger, string setting, string type);

    /// <summary>Refuses a value that does not read as the type the setting declares.</summary>
    [MessageLogging(
        EventId = 21031,
        Level = LogLevel.Warning,
        Message = "Setting '{setting}' was refused: its value is not a {dataType}",
        ClientMessage = "Setting '{setting}' must be a {dataType}")]
    public static partial IGenericMessage SettingNotReadable(ILogger<T> logger, string setting, string dataType);

    /// <summary>Refuses a value given for a secret setting.</summary>
    [MessageLogging(
        EventId = 21032,
        Level = LogLevel.Warning,
        Message = "Setting '{setting}' was refused: it is a secret and its value was sent",
        ClientMessage = "Setting '{setting}' is a secret: do not send its value, name it with secretManagerName and secretKeyName")]
    public static partial IGenericMessage SettingIsSecret(ILogger<T> logger, string setting);

    /// <summary>Refuses a notification made without a setting the type requires.</summary>
    [MessageLogging(
        EventId = 21033,
        Level = LogLevel.Warning,
        Message = "A {type} notification was refused: setting '{setting}' is required",
        ClientMessage = "Setting '{setting}' is required for a {type} notification")]
    public static partial IGenericMessage SettingMissing(ILogger<T> logger, string setting, string type);

    /// <summary>Refuses, when the host starts, a notification type that declares settings its configuration cannot take because they are init-only (FDW-8590).</summary>
    [MessageLogging(
        EventId = 61030,
        Level = LogLevel.Critical,
        Message = "The {type} notification type declares the settings {settings}, which its configuration {configuration} has as init-only properties, so a notification of the type cannot take them. Give the properties setters",
        ClientMessage = "A notification type declares settings its configuration cannot take, so the host does not start")]
    public static partial IGenericMessage SettingsInitOnly(ILogger<T> logger, string type, string settings, string configuration);

    /// <summary>
    /// Refuses a notification type whose configuration has no mapper, so none of its settings can be set (FDW-8590): when the host starts, and at the call
    /// where a setting is given. Before, the setting was answered as set while nothing was set.
    /// </summary>
    [MessageLogging(
        EventId = 61031,
        Level = LogLevel.Critical,
        Message = "The {type} notification type declares settings, but its configuration {configuration} has no mapper, so a notification of the type cannot take them. Give the configuration [GenerateMapper]",
        ClientMessage = "A notification type's configuration cannot take its settings, so the host does not start")]
    public static partial IGenericMessage ConfigurationNotMapped(ILogger<T> logger, string type, string configuration);

    /// <summary>Refuses a notification that needs a secret it does not name.</summary>
    [MessageLogging(
        EventId = 21034,
        Level = LogLevel.Warning,
        Message = "A {type} notification was refused: secret setting '{setting}' is not named",
        ClientMessage = "Setting '{setting}' is a secret and is not named: give secretManagerName and secretKeyName")]
    public static partial IGenericMessage SettingSecretNotNamed(ILogger<T> logger, string setting, string type);
}
