using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Rights;

/// <summary>Messages about removing the rights of a schedule or webhook.</summary>
/// <typeparam name="T">The logging class.</typeparam>
[MessageLoggingTypeCode("RUNRIGHTS")]
public static partial class RunRightsRemovalLog<T>
{
    /// <summary>The caller manages neither side.</summary>
    [MessageLogging(EventId = 100021, Level = LogLevel.Warning,
        Message = "The rights of the {holderKind} {holderId} are not removed: the caller manages no workspace that owns what it runs",
        ClientMessage = "The rights of the {holderKind} are not removed: you manage no workspace that owns what it runs. A manager of an owning workspace can remove them.")]
    public static partial IGenericMessage NotPermitted(ILogger<T> logger, string holderKind, Guid holderId);

    /// <summary>There is no such holder.</summary>
    [MessageLogging(EventId = 30970, Level = LogLevel.Warning, Message = "No {holderKind} {holderId} holds rights the caller may remove",
        ClientMessage = "That {holderKind} holds no rights you can remove.")]
    public static partial IGenericMessage NotFound(ILogger<T> logger, string holderKind, Guid holderId);

    /// <summary>Rights removed.</summary>
    [MessageLogging(EventId = 11972, Level = LogLevel.Information,
        Message = "User {userId} removed the rights of the {holderKind} '{name}' ({holderId}) of tenant {tenantId}: it is switched off, run roles removed [{roles}], grant revoked {grantId}")]
    public static partial IGenericMessage Removed(
        ILogger<T> logger, string userId, string holderKind, string name, Guid holderId, string tenantId, string roles, string grantId);

    /// <summary>A removal that wrote only part, or nothing.</summary>
    [MessageLogging(EventId = 61972, Level = LogLevel.Error,
        Message = "User {userId} did not remove the rights of the {holderKind} {holderId} (grant {grantId}): switched off and roles removed: {switchedOff}; {reason}",
        ClientMessage = "The removal of the rights of the {holderKind} did not finish. Remove them again; if it fails again, tell an administrator.")]
    public static partial IGenericMessage NotRemoved(
        ILogger<T> logger, string userId, string holderKind, Guid holderId, string grantId, bool switchedOff, string? reason);
}
