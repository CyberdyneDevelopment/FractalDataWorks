using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Logging;

/// <summary>
/// Structured log messages for <c>SqlUserNotificationPreferenceService</c>.
/// Uses EventIds 7595-7600 (notification domain range 7501-7600).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("NOTIFICATION")]
public static partial class UserNotificationPreferenceLog<T>
{
    /// <summary>Logs when preferences are being loaded for a user.</summary>
    [MessageLogging(
        EventId = 11013,
        Level = LogLevel.Debug,
        Message = "Loading notification preferences for user {userId}")]
    public static partial IGenericMessage LoadingPreferences(ILogger<T> logger, Guid userId);

    /// <summary>Logs when a preference query fails.</summary>
    [MessageLogging(
        EventId = 71006,
        Level = LogLevel.Error,
        Message = "Failed to query notification preferences for user {userId}")]
    public static partial IGenericMessage QueryFailed(ILogger<T> logger, Exception exception, Guid userId);

    /// <summary>Logs when preferences are being saved for a user.</summary>
    [MessageLogging(
        EventId = 11014,
        Level = LogLevel.Debug,
        Message = "Saving {count} notification preferences for user {userId}")]
    public static partial IGenericMessage SavingPreferences(ILogger<T> logger, int count, Guid userId);

    /// <summary>Logs when a preference write fails.</summary>
    [MessageLogging(
        EventId = 71007,
        Level = LogLevel.Error,
        Message = "Failed to persist notification preference {notificationType}/{channel} for user {userId}")]
    public static partial IGenericMessage SaveFailed(
        ILogger<T> logger,
        Exception exception,
        string notificationType,
        string channel,
        Guid userId);

    /// <summary>Logs when preferences are successfully persisted for a user.</summary>
    [MessageLogging(
        EventId = 11015,
        Level = LogLevel.Information,
        Message = "Persisted {count} notification preferences for user {userId}")]
    public static partial IGenericMessage PreferencesPersisted(ILogger<T> logger, int count, Guid userId);

    /// <summary>
    /// Logs that the caller cancelled a read or save of a user's notification preferences. A cancel is not a failure, so the line sits in band 1
    /// and the result is returned through <c>Cancelled.From</c> (FDW-6066).
    /// </summary>
    [MessageLogging(
        EventId = 11008,
        Level = LogLevel.Information,
        Message = "A read or save of the notification preferences of user {userId} was cancelled by its caller")]
    public static partial IGenericMessage PreferencesCancelled(ILogger<T> logger, Guid userId);
}
