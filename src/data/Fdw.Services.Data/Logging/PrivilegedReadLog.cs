using Fdw.Messages;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// MessageLogging for the refusal of a read that asks for a Privileged column (FDW-8718): one method and code per reason, the code is the number
/// (5xxxx answers 401, 10xxxx answers 403, 9xxxx answers 500).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class PrivilegedReadLog<T>
{
    /// <summary>PrivilegedReadCallerNotIdentified: the read asks for privileged columns and no caller is established.</summary>
    [MessageLogging(EventId = 51030, Level = LogLevel.Warning, Message = "A read of container '{container}' asks for privileged columns and no caller is established",
        ClientMessage = "Sign in to read privileged columns.")]
    public static partial IGenericMessage PrivilegedReadCallerNotIdentified(ILogger<T> logger, string container);

    /// <summary>PrivilegedReadNotHeld: the caller does not hold the permission the data gateway names for a privileged read.</summary>
    [MessageLogging(EventId = 101030, Level = LogLevel.Warning, Message = "User '{userId}' asked container '{container}' for privileged columns and does not hold '{permission}'",
        ClientMessage = "Reading privileged columns needs the permission {permission}.")]
    public static partial IGenericMessage PrivilegedReadNotHeld(ILogger<T> logger, string userId, string container, string permission);

    /// <summary>PrivilegedReadPermissionNotConfigured: the read asks for privileged columns and the data gateway names no permission for it.</summary>
    [MessageLogging(EventId = 91030, Level = LogLevel.Error, Message = "A read of container '{container}' asks for privileged columns and the data gateway's PrivilegedReadPermission is not configured, so no caller can be admitted",
        ClientMessage = "Privileged columns cannot be read: the server has not named the permission that allows it.")]
    public static partial IGenericMessage PrivilegedReadPermissionNotConfigured(ILogger<T> logger, string container);
}
