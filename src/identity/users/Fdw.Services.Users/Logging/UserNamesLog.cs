using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Logging;

/// <summary>
/// MessageLogging for the lookup of a person's user name (FDW-2199).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("USERS")]
public static partial class UserNamesLog<T>
{
    /// <summary>Logs that a person's user name is being read.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The structured message for the event.</returns>
    // Why Trace: an "about to" record of a per-call read.
    [MessageLogging(EventId = 11100, Level = LogLevel.Trace, Message = "Reading the user name of '{userId}'")]
    public static partial IGenericMessage Reading(ILogger<T> logger, Guid userId);

    /// <summary>The signed-in person has no account to take a name from. The account is missing (category 3), and signing in again would not bring it.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The structured message for the event.</returns>
    [MessageLogging(EventId = 32737, Level = LogLevel.Warning, Message = "The signed-in person '{userId}' has no user account, so there is no name to record")]
    public static partial IGenericMessage AccountNotFound(ILogger<T> logger, Guid userId);

    /// <summary>The person's account has no user name. An authentication failure (category 5).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The structured message for the event.</returns>
    [MessageLogging(EventId = 61101, Level = LogLevel.Warning, Message = "The user account of '{userId}' has no user name, so there is no name to record")]
    public static partial IGenericMessage NameBlank(ILogger<T> logger, Guid userId);
}
