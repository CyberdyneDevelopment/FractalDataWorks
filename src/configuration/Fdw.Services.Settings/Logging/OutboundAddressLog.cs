using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Logging;

/// <summary>
/// MessageLogging for the check of an address the host is about to call (FDW-9221).
/// EventId range: 62070-62079.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SETTINGS")]
public static partial class OutboundAddressLog<T>
{
    /// <summary>Logs an address the platform administrator's list allows.</summary>
    [MessageLogging(EventId = 62070, Level = LogLevel.Trace,
        Message = "The address '{address}' is listed by the server setting '{setting}' and is allowed")]
    public static partial IGenericMessage Allowed(ILogger<T> logger, string address, string setting);
}
