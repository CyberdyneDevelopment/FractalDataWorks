using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Logging;

/// <summary>
/// Structured log messages for sending a notification through a named rule.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("NOTIFICATION")]
public static partial class RuleNotificationLog<T>
{
    /// <summary>Logs a rule that declined a notification because it is disabled or its scope does not match.</summary>
    [MessageLogging(
        EventId = 11020,
        Level = LogLevel.Information,
        Message = "Notification rule '{ruleName}' declined the notification: {reason}")]
    public static partial IGenericMessage RuleDeclined(ILogger<T> logger, string ruleName, string reason);

    /// <summary>Logs a notification sent through a rule.</summary>
    [MessageLogging(
        EventId = 11021,
        Level = LogLevel.Information,
        Message = "Notification sent through rule '{ruleName}' on channel '{channelName}'")]
    public static partial IGenericMessage RuleNotificationSent(ILogger<T> logger, string ruleName, string channelName);

    /// <summary>Logs a rule that names a notification service that cannot be resolved.</summary>
    [MessageLogging(
        EventId = 30002,
        Level = LogLevel.Warning,
        Message = "Notification rule '{ruleName}' references unresolved channel '{channelName}'")]
    public static partial IGenericMessage RuleChannelUnresolved(ILogger<T> logger, string ruleName, string channelName);

    /// <summary>Logs a rule whose configured notification rules could not be read.</summary>
    [MessageLogging(
        EventId = 71008,
        Level = LogLevel.Warning,
        Message = "Notification rule '{ruleName}' could not be read: {reason}")]
    public static partial IGenericMessage RuleReadFailed(ILogger<T> logger, string ruleName, string? reason);

    /// <summary>Logs a rule that was named for something that happened in a tenant the rule does not belong to.</summary>
    [MessageLogging(
        EventId = 61020,
        Level = LogLevel.Warning,
        Message = "Notification rule '{ruleName}' declined the notification: it belongs to another tenant than '{tenantId}', whose notification this is, and is not one of the platform's")]
    public static partial IGenericMessage RuleOfAnotherTenant(ILogger<T> logger, string ruleName, Guid tenantId);

    /// <summary>Logs a send through a rule that the channel failed.</summary>
    [MessageLogging(
        EventId = 71009,
        Level = LogLevel.Warning,
        Message = "Notification through rule '{ruleName}' on channel '{channelName}' failed: {reason}")]
    public static partial IGenericMessage RuleNotificationSendFailed(ILogger<T> logger, string ruleName, string channelName, string? reason);
}
