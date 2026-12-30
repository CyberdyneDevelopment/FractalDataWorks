using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.TokenManagers.Logging;

/// <summary>
/// MessageLogging for token revocation.
/// </summary>
/// <remarks>
/// EventId range: 11014–11016 for the log lines (band 1); the failures keep their own numbers. Only the <c>jti</c> and user id appear — never the token itself, which
/// is a bearer credential and reaches whoever can read logs.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TOKENMANAGER")]
internal static partial class RevocationLog<T>
{
    /// <summary>A presented token is being checked against the deny-list.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jti">The token being checked.</param>
    [MessageLogging(EventId = 11014, Level = LogLevel.Trace,
        Message = "Checking revocation for token {jti}")]
    internal static partial IGenericMessage Checking(ILogger<T> logger, Guid jti);

    /// <summary>A token was deny-listed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jti">The revoked token's <c>jti</c> claim.</param>
    [MessageLogging(EventId = 11015, Level = LogLevel.Information,
        Message = "Token {jti} revoked")]
    internal static partial IGenericMessage Revoked(ILogger<T> logger, Guid jti);

    /// <summary>Writing the revocation row failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jti">The token that could not be revoked.</param>
    [MessageLogging(EventId = 71007, Level = LogLevel.Error,
        Message = "Failed to revoke token {jti}")]
    internal static partial IGenericMessage RevokeFailed(ILogger<T> logger, Guid jti);

    /// <summary>A presented token's <c>jti</c> was found on the deny-list.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jti">The revoked token's <c>jti</c> claim.</param>
    [MessageLogging(EventId = 91197, Level = LogLevel.Warning,
        Message = "Rejected token {jti}: previously revoked")]
    internal static partial IGenericMessage PresentedRevoked(ILogger<T> logger, Guid jti);

    /// <summary>Checking the deny-list failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jti">The token whose revocation status could not be checked.</param>
    [MessageLogging(EventId = 71008, Level = LogLevel.Error,
        Message = "Failed to check revocation for token {jti}")]
    internal static partial IGenericMessage CheckFailed(ILogger<T> logger, Guid jti);

    /// <summary>Every live session of a user was ended.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The user.</param>
    /// <param name="revokedAt">The cut-off; tokens issued at or before it are rejected.</param>
    [MessageLogging(EventId = 11016, Level = LogLevel.Information,
        Message = "Ended every session of user {userId} issued at or before {revokedAt}")]
    internal static partial IGenericMessage UserRevoked(ILogger<T> logger, Guid userId, DateTimeOffset revokedAt);

    /// <summary>Writing a user's session cut-off failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The user whose sessions could not be ended.</param>
    [MessageLogging(EventId = 71009, Level = LogLevel.Error,
        Message = "Failed to end the sessions of user {userId}")]
    internal static partial IGenericMessage UserRevokeFailed(ILogger<T> logger, Guid userId);

    /// <summary>A presented token was issued before its subject's sessions were ended.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jti">The rejected token's <c>jti</c> claim.</param>
    /// <param name="userId">The token's subject.</param>
    [MessageLogging(EventId = 91208, Level = LogLevel.Warning,
        Message = "Rejected token {jti}: issued before the sessions of user {userId} were ended")]
    internal static partial IGenericMessage PresentedUserRevoked(ILogger<T> logger, Guid jti, Guid userId);

    /// <summary>Asking whether a user's sessions were ended since a moment failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The user.</param>
    [MessageLogging(EventId = 91210, Level = LogLevel.Error,
        Message = "Failed to read whether the sessions of user {userId} were ended")]
    internal static partial IGenericMessage EndedCheckFailed(ILogger<T> logger, Guid userId);
}
