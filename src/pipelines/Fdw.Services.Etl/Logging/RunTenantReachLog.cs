using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>MessageLogging for the check of a caller's tenant before a run's operational rows are read or written (FDW-10434). EventId range: 101413-101414, which answer 403.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RUNTENANTREACH")]
public static partial class RunTenantReachLog<T>
{
    /// <summary>Logs a caller who does not reach the tenant of the rows.</summary>
    [MessageLogging(EventId = 101413, Level = LogLevel.Error,
        Message = "The caller does not reach tenant {tenantId}, so {operation} is refused",
        ClientMessage = "That is not in a tenant you act in")]
    public static partial IGenericMessage TenantNotReached(ILogger<T> logger, Guid tenantId, string operation);

    /// <summary>Logs a claim call for a run the caller did not claim, or a sweep that is not the host's own work.</summary>
    [MessageLogging(EventId = 101414, Level = LogLevel.Error,
        Message = "{procedure} is refused: outside the system context it takes only runs that were claimed through the same service, and at least one",
        ClientMessage = "That run's claim is not yours")]
    public static partial IGenericMessage ClaimNotCallers(ILogger<T> logger, string procedure);
}
