using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Rights;

/// <summary>Messages about saves judged against the rights others gave.</summary>
/// <typeparam name="T">The logging class.</typeparam>
[MessageLoggingTypeCode("RUNRIGHTS")]
public static partial class RunContentSaveLog<T>
{
    /// <summary>The change would run with rights the caller does not have.</summary>
    [MessageLogging(EventId = 100020, Level = LogLevel.Warning,
        Message = "The {kind} '{name}' is not saved: it would run with another person's rights ({blocking}; {hidden} more in other tenants: {references})",
        ClientMessage = "The {kind} '{name}' is not saved: it would run with rights you do not have. Blocking: {blocking}. Others you cannot see: {hidden} ({references}). The person who gave the rights, or a holder of the run roles, can save it; you can state your own rights on the schedule or webhook; or a workspace manager can remove the rights.")]
    public static partial IGenericMessage UsesAnotherPersonsRights(ILogger<T> logger, string kind, string name, string blocking, int hidden, string references);

    /// <summary>The holders could not be read.</summary>
    [MessageLogging(EventId = 61970, Level = LogLevel.Error,
        Message = "The {kind} '{name}' is not saved: who has given rights to run it could not be read ({reason})",
        ClientMessage = "The {kind} '{name}' is not saved: this server could not read whose rights it would run with. Tell an administrator.")]
    public static partial IGenericMessage HoldersNotRead(ILogger<T> logger, string kind, string name, string reason);

    /// <summary>A contributor of holders is not registered.</summary>
    [MessageLogging(EventId = 61971, Level = LogLevel.Error,
        Message = "The {kind} '{name}' is not saved: this host registers no reader of {holderKind} rights",
        ClientMessage = "The {kind} '{name}' is not saved: this server cannot read {holderKind} rights. Tell an administrator.")]
    public static partial IGenericMessage ContributorMissing(ILogger<T> logger, string kind, string name, string holderKind);

    /// <summary>A change that no holder stands against.</summary>
    [MessageLogging(EventId = 11970, Level = LogLevel.Trace, Message = "The {kind} '{name}' changes what runs; {count} holder(s) have rights the caller does not")]
    public static partial IGenericMessage Judged(ILogger<T> logger, string kind, string name, int count);

    /// <summary>Why a holder's run roles stand against the caller.</summary>
    [MessageLogging(EventId = 11971, Level = LogLevel.Debug, Message = "The caller does not hold the run roles of {holderKind} '{name}': {reason}")]
    public static partial IGenericMessage RolesNotHeld(ILogger<T> logger, string holderKind, string name, string reason);
}
