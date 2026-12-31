using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The endpoint checks of <see cref="EndpointCheckTypes"/> (FDW-9707): the order they are put in, and each declaration that stops the host because
/// the order cannot be decided.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTCHECK")]
public static partial class EndpointCheckLog<T>
{
    /// <summary>Logs the checks about to be put in order.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "Ordering {count} endpoint check(s)")]
    public static partial IGenericMessage Ordering(ILogger<T> logger, int count);

    /// <summary>Logs the checks in the order every endpoint runs them.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Debug,
        Message = "Endpoints run their checks in this order: {checks}")]
    public static partial IGenericMessage Ordered(ILogger<T> logger, string checks);

    /// <summary>Logs a check that states no order; the host stops.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Critical,
        Message = "The endpoint check '{check}' ({type}) states no order, so the place it runs among the endpoint checks cannot be decided; give it an order no other check states")]
    public static partial IGenericMessage OrderMissing(ILogger<T> logger, string check, string type);

    /// <summary>Logs two or more checks that state the same order; the host stops.</summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Critical,
        Message = "The endpoint checks {checks} all state the order {order}, so which runs first cannot be decided; give each check an order no other check states")]
    public static partial IGenericMessage OrderCollision(ILogger<T> logger, string checks, int order);
}
