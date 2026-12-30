using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Abstractions.Logging;

/// <summary>MessageLogging for <see cref="Security.TenantActing"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHENTICATION")]
public static partial class TenantActingLog<T>
{
    /// <summary>Logs that the caller's authentication context was swapped for a run in another tenant.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenantId">The tenant the run acts in.</param>
    /// <param name="purpose">What the run is for.</param>
    /// <param name="callerTenantId">The tenant the caller was acting in, or empty when it had none.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11750, Level = LogLevel.Information,
        Message = "Acting in tenant {tenantId} for '{purpose}'; the caller was acting in {callerTenantId}")]
    public static partial IGenericMessage ActingInOtherTenant(ILogger<T> logger, Guid tenantId, string purpose, string callerTenantId);
}
