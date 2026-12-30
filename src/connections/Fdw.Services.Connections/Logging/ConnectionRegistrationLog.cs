using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Logging;

/// <summary>Messages of what the connection domain needs another domain to have registered (FDW-4459).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CONNECTIONS")]
public static partial class ConnectionRegistrationLog<T>
{
    /// <summary>The host registered the connection domain but nothing registered the cross-tenant change policy it asks before it enables a connection.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 60340, Level = LogLevel.Critical,
        Message = "The connection domain is registered but nothing registered ICrossTenantChangePolicy, which it asks before a connection is enabled; register the Settings service type (Fdw.Services.Settings, SettingsServiceTypes), which registers it; the host does not start",
        ClientMessage = "The connection domain needs the Settings service type to be registered, and it is not")]
    public static partial IGenericMessage CrossTenantChangePolicyNotRegistered(ILogger<T> logger);

    /// <summary>The host registered the connection domain but nothing registered the descriptions writer it writes each connection's description with (FDW-6208).</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 60381, Level = LogLevel.Critical,
        Message = "The connection domain is registered but nothing registered IDescriptionWriter, which it writes each connection's description with in the unit of the write; register the Descriptions service type (Fdw.Services.Descriptions, DescriptionServiceTypes); the host does not start",
        ClientMessage = "The connection domain needs the Descriptions service type to be registered, and it is not")]
    public static partial IGenericMessage DescriptionWriterNotRegistered(ILogger<T> logger);

    /// <summary>The host runs the connection health monitor but nothing registered the evaluations it judges each check with (FDW-9498).</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 60392, Level = LogLevel.Critical,
        Message = "The host runs the connection health monitor but nothing registered IEvaluations<ConnectionCheck>, which the monitor judges each check of a connection with; register the Evaluations service type (Fdw.Operations, EvaluationTypes), or set ConnectionTypes.HealthMonitorRuns to false before Register; the host does not start",
        ClientMessage = "The connection health monitor needs the Evaluations service type to be registered, and it is not")]
    public static partial IGenericMessage ConnectionCheckEvaluationsNotRegistered(ILogger<T> logger);
}
