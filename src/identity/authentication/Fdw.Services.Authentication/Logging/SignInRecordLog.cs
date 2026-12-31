using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Logging;

/// <summary>
/// MessageLogging for the log of sign-ins (FDW-2729). A user id and a flow name are safe to log; nothing the person presented is.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SIGNIN")]
public static partial class SignInRecordLog<T>
{
    /// <summary>A sign-in was recorded.</summary>
    [MessageLogging(EventId = 11520, Level = LogLevel.Debug,
        Message = "Recorded the sign-in of user '{userId}' by flow '{flowName}' at {at} (address known: {addressKnown}, user agent known: {agentKnown})")]
    public static partial IGenericMessage Recorded(ILogger<T> logger, string userId, string flowName, string at, bool addressKnown, bool agentKnown);

    /// <summary>A sign-in could not be written.</summary>
    [MessageLogging(EventId = 71007, Level = LogLevel.Error,
        Message = "The sign-in of user '{userId}' was not recorded: {reason}")]
    public static partial IGenericMessage Failed(ILogger<T> logger, string userId, string? reason);

    /// <summary>The last sign-ins could not be read.</summary>
    [MessageLogging(EventId = 71008, Level = LogLevel.Error,
        Message = "The last sign-in of {users} user(s) could not be read: {reason}")]
    public static partial IGenericMessage ReadFailed(ILogger<T> logger, int users, string? reason);

    /// <summary>One person's sign-ins could not be read.</summary>
    [MessageLogging(EventId = 71009, Level = LogLevel.Error,
        Message = "The sign-ins of user '{userId}' could not be read: {reason}")]
    public static partial IGenericMessage ListFailed(ILogger<T> logger, string userId, string? reason);
}
