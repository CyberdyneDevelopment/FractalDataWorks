using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Authentication.Recheck;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Logging;

/// <summary>MessageLogging for the comparison of a credential with its holder's ended sign-ins (FDW-8503).</summary>
[MessageLoggingTypeCode("AUTHENTICATION")]
internal static partial class AccessRecheckLog
{
    [MessageLogging(EventId = 11013, Level = LogLevel.Debug,
        Message = "RecheckAccessAfterIssue is off, so the credential of user {userId} was not compared with the user's ended sign-ins")]
    internal static partial IGenericMessage SwitchedOff(ILogger<AccessRecheck> logger, Guid userId);

    [MessageLogging(EventId = 11014, Level = LogLevel.Trace,
        Message = "No sign-in of user {userId} was ended since the access was read at {readAt}")]
    internal static partial IGenericMessage Unchanged(ILogger<AccessRecheck> logger, Guid userId, DateTimeOffset readAt);

    [MessageLogging(EventId = 41006, Level = LogLevel.Warning,
        Message = "The sign-ins of user {userId} were ended after the access was read at {readAt}, so the credential issued from it is not given out; signing in again reads the access as it is now")]
    internal static partial IGenericMessage SignInsEndedSinceTheRead(ILogger<AccessRecheck> logger, Guid userId, DateTimeOffset readAt);

    [MessageLogging(EventId = 41007, Level = LogLevel.Warning,
        Message = "The moment the access of user {userId} was read is not recorded, so the credential cannot be compared with the user's ended sign-ins and is not given out; signing in again records it")]
    internal static partial IGenericMessage ReadMomentNotRecorded(ILogger<AccessRecheck> logger, Guid userId);

    [MessageLogging(EventId = 61140, Level = LogLevel.Error,
        Message = "The server setting RecheckAccessAfterIssue states '{value}', which is neither true nor false")]
    internal static partial IGenericMessage SettingUnreadable(ILogger<AccessRecheck> logger, string value);

    [MessageLogging(EventId = 61141, Level = LogLevel.Error,
        Message = "The setting RecheckAccessAfterIssue has no server setting row and no declared default, so no credential can be given out")]
    internal static partial IGenericMessage SettingNotDeclared(ILogger<AccessRecheck> logger);
}
