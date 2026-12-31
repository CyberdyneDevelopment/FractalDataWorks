using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Documents.Records.Logging;

/// <summary>
/// MessageLogging for FDW's document record store (FDW-3673): what it sends to an organization's DocumentRecord connection and what it refuses
/// before sending. EventIds: 11008 (the log line, band 1) and 22201 (the refusal).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DOCUMENTS")]
public static partial class DocumentRecordStoreLog<T>
{
    /// <summary>Logs a command sent to the organization's connection.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Debug, Message = "Sending the '{command}' command for organization '{organizationId}' to its DocumentRecord connection")]
    public static partial IGenericMessage CommandSent(ILogger<T> logger, string command, Guid organizationId);

    /// <summary>Logs a command refused before it was sent.</summary>
    [MessageLogging(EventId = 22201, Level = LogLevel.Warning, Message = "The '{command}' command for organization '{organizationId}' was refused before it was sent: {reason}")]
    public static partial IGenericMessage CommandRefused(ILogger<T> logger, string command, Guid organizationId, string reason);

    /// <summary>Logs where a link target stands in the domain that owns it, as the check read it.</summary>
    [MessageLogging(EventId = 22202, Level = LogLevel.Trace, Message = "The link target '{targetKind}' '{targetId}' of organization '{organizationId}' stands as '{state}' in its domain")]
    public static partial IGenericMessage LinkTargetChecked(ILogger<T> logger, string targetKind, Guid targetId, Guid organizationId, string state);

    /// <summary>Logs a link target kind that two places answer for.</summary>
    [MessageLogging(EventId = 22203, Level = LogLevel.Error, Message = "The link target kind '{targetKind}' is answered by more than one source: {sources}")]
    public static partial IGenericMessage LinkTargetKindClaimedTwice(ILogger<T> logger, string targetKind, string sources);
}
