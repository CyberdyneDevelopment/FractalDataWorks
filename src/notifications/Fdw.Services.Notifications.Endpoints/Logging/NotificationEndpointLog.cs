using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Endpoints.Logging;

/// <summary>
/// High-performance MessageLogging for notification endpoint operations.
/// EventId range: 4250-4299
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS8")]
public static partial class NotificationEndpointLog<T>
{
    /// <summary>Logs when listing notifications.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Trace,
        Message = "Listing notifications")]
    public static partial IGenericMessage ListingNotifications(ILogger<T> logger);

    /// <summary>Logs when getting a notification by name.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "Getting notification '{notificationName}'")]
    public static partial IGenericMessage GettingNotification(ILogger<T> logger, string notificationName);

    /// <summary>Logs when a notification is not found.</summary>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning,
        Message = "Notification '{notificationName}' not found",
        ClientMessage = "Notification '{notificationName}' was not found")]
    public static partial IGenericMessage NotificationNotFound(ILogger<T> logger, string notificationName);

    /// <summary>Logs when listing notification rules.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Trace,
        Message = "Listing notification rules")]
    public static partial IGenericMessage ListingNotificationRules(ILogger<T> logger);

    /// <summary>Logs when getting a notification rule by name.</summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Trace,
        Message = "Getting notification rule '{ruleName}'")]
    public static partial IGenericMessage GettingNotificationRule(ILogger<T> logger, string ruleName);

    /// <summary>Logs when a notification rule is not found.</summary>
    [MessageLogging(EventId = 31001, Level = LogLevel.Warning,
        Message = "Notification rule '{ruleName}' not found")]
    public static partial IGenericMessage NotificationRuleNotFound(ILogger<T> logger, string ruleName);

    /// <summary>Logs when listing user notification preferences.</summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Trace,
        Message = "Listing notification preferences for user '{userId}'")]
    public static partial IGenericMessage ListingUserPreferences(ILogger<T> logger, string userId);

    /// <summary>Logs when updating user notification preferences.</summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Information,
        Message = "Updated notification preferences for user '{userId}'")]
    public static partial IGenericMessage UpdatedUserPreferences(ILogger<T> logger, string userId);

    /// <summary>Logs when listing notification lists.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Trace,
        Message = "Listing notification lists")]
    public static partial IGenericMessage ListingNotificationLists(ILogger<T> logger);

    /// <summary>Logs when getting a notification list by name.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Trace,
        Message = "Getting notification list '{listName}'")]
    public static partial IGenericMessage GettingNotificationList(ILogger<T> logger, string listName);

    /// <summary>Logs when a notification list is not found.</summary>
    [MessageLogging(EventId = 31002, Level = LogLevel.Warning,
        Message = "Notification list '{listName}' not found")]
    public static partial IGenericMessage NotificationListNotFound(ILogger<T> logger, string listName);

    /// <summary>Logs when listing notification recipients for a rule.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Trace,
        Message = "Listing notification recipients for rule '{ruleName}'")]
    public static partial IGenericMessage ListingNotificationRecipients(ILogger<T> logger, string ruleName);

    /// <summary>Logs when listing notification conditions for a rule.</summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Trace,
        Message = "Listing notification conditions for rule '{ruleName}'")]
    public static partial IGenericMessage ListingNotificationConditions(ILogger<T> logger, string ruleName);

    /// <summary>Logs when listing notification list members.</summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Trace,
        Message = "Listing members for notification list '{listName}'")]
    public static partial IGenericMessage ListingNotificationListMembers(ILogger<T> logger, string listName);

    /// <summary>Logs when user preferences are not found.</summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Warning,
        Message = "No notification preferences found for user '{userId}', returning defaults")]
    public static partial IGenericMessage UserPreferencesNotFound(ILogger<T> logger, string userId);

    /// <summary>
    /// Warning: a create named an implementation the Notification domain does not have, or none. A validation refusal (category 2), so the
    /// caller is answered with a client error that names the implementations that exist.
    /// </summary>
    [MessageLogging(EventId = 21000, Level = LogLevel.Warning,
        Message = "Cannot create notification '{notificationName}': notificationType '{implementationName}' is not a Notification implementation; the implementations are {knownImplementations}",
        ClientMessage = "notificationType '{implementationName}' is not a notification type; send one of {knownImplementations}")]
    public static partial IGenericMessage UnknownNotificationImplementation(
        ILogger<T> logger,
        string notificationName,
        string? implementationName,
        string knownImplementations);

    /// <summary>Logs at Trace level that the settings of a notification are being set.</summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Trace, Message = "Setting the settings of notification '{notificationName}'")]
    public static partial IGenericMessage SettingNotificationSettings(ILogger<T> logger, string notificationName);

    /// <summary>Logs at Information level that the settings of a notification were set.</summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Information, Message = "Set the settings of notification '{notificationName}'")]
    public static partial IGenericMessage NotificationSettingsSet(ILogger<T> logger, string notificationName);

    /// <summary>Logs that list user preferences failed unexpectedly.</summary>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error, Message = "List user preferences failed unexpectedly", ClientMessage = "List user preferences failed unexpectedly")]
    public static partial IGenericMessage ListUserPreferencesFaulted(ILogger<T> logger);

    /// <summary>Logs that update user preferences failed unexpectedly.</summary>
    [MessageLogging(EventId = 90002, Level = LogLevel.Error, Message = "Update user preferences failed unexpectedly", ClientMessage = "Update user preferences failed unexpectedly")]
    public static partial IGenericMessage UpdateUserPreferencesFaulted(ILogger<T> logger);
}
