using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Logging;

/// <summary>
/// Structured logging for user credential operations.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("USERS")]
public static partial class UserCredentialLog<T>
{
    /// <summary>Logs that no current credential was found for the given user and secret type.</summary>
    [MessageLogging(EventId = 31018, Level = LogLevel.Warning,
        Message = "No current credential found for user {userId} type {secretType}")]
    public static partial IGenericMessage CredentialNotFound(ILogger<T> logger, Guid userId, string secretType);

    /// <summary>Logs that credential verification failed for the given user and secret type.</summary>
    [MessageLogging(EventId = 51006, Level = LogLevel.Warning,
        Message = "Credential verification failed for user {userId} type {secretType}")]
    public static partial IGenericMessage VerificationFailed(ILogger<T> logger, Guid userId, string secretType);

    /// <summary>Logs that a credential was successfully stored for the given user.</summary>
    [MessageLogging(EventId = 11029, Level = LogLevel.Information,
        Message = "Credential stored for user {userId} type {secretType} algorithm {algorithmName}")]
    public static partial IGenericMessage Stored(ILogger<T> logger, Guid userId, string secretType, string algorithmName);

    /// <summary>Logs that storing a credential failed for the given user and secret type.</summary>
    [MessageLogging(EventId = 71036, Level = LogLevel.Error,
        Message = "Failed to store credential for user {userId} type {secretType}")]
    public static partial IGenericMessage StoreFailed(ILogger<T> logger, Guid userId, string secretType);

    /// <summary>Logs that a force-password-change flag was set for the given user.</summary>
    [MessageLogging(EventId = 11030, Level = LogLevel.Information,
        Message = "Force password change set for user {userId}")]
    public static partial IGenericMessage ForceChangeSet(ILogger<T> logger, Guid userId);

    /// <summary>Logs that setting the force-password-change flag failed for the given user.</summary>
    [MessageLogging(EventId = 71037, Level = LogLevel.Error,
        Message = "Failed to set force password change for user {userId}")]
    public static partial IGenericMessage ForceChangeFailed(ILogger<T> logger, Guid userId);

    /// <summary>Logs that a user's credential was removed (FDW-910).</summary>
    [MessageLogging(EventId = 11031, Level = LogLevel.Information,
        Message = "Credential removed for user {userId} type {secretType}")]
    public static partial IGenericMessage Removed(ILogger<T> logger, Guid userId, string secretType);

    /// <summary>Logs that removing a user's credential failed (FDW-910).</summary>
    [MessageLogging(EventId = 71038, Level = LogLevel.Error,
        Message = "Failed to remove credential for user {userId} type {secretType}")]
    public static partial IGenericMessage RemoveFailed(ILogger<T> logger, Guid userId, string secretType);
}
