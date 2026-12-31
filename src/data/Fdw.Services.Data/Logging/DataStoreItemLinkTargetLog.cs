using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for the check of a data path or data container as a document link target (FDW-8979). EventIds come from the shared "DATA" series.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataStoreItemLinkTargetLog<T>
{
    /// <summary>Logs how many current stores hold a link target's path or container.</summary>
    [MessageLogging(EventId = 11969, Level = LogLevel.Trace,
        Message = "The link target '{targetKind}' '{targetId}' of organization '{organizationId}' is held by {holders} current data stores")]
    public static partial IGenericMessage Checked(ILogger<T> logger, string targetKind, Guid targetId, Guid organizationId, int holders);
}
