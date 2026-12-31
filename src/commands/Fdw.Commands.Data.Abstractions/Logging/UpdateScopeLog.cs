using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Abstractions.Logging;

/// <summary>
/// MessageLogging methods for the update scope rule (<see cref="UpdateScope"/>, FDW-8698).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("UPDATESCOPE")]
public static partial class UpdateScopeLog<T>
{
    /// <summary>
    /// Logs an update a translator refused because it could write a field its read did not return, or states fields it cannot set.
    /// </summary>
    [MessageLogging(EventId = 20101, Level = LogLevel.Warning,
        Message = "An Update on container '{containerName}' is refused: {problem}",
        ClientMessage = "An update of '{containerName}' was refused: {problem}")]
    public static partial IGenericMessage Refused(ILogger<T> logger, string containerName, string problem);
}
