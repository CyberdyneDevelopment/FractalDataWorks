using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Logging;

/// <summary>
/// MessageLogging for the check of a recipient the host is about to send to (FDW-9245).
/// EventId range: 62080-62089.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SETTINGS")]
public static partial class RecipientDomainLog<T>
{
    /// <summary>Logs a recipient domain the platform administrator's list allows.</summary>
    [MessageLogging(EventId = 62080, Level = LogLevel.Trace,
        Message = "The recipient domain '{domain}' is listed by the server setting '{setting}' and is allowed")]
    public static partial IGenericMessage Allowed(ILogger<T> logger, string domain, string setting);
}
