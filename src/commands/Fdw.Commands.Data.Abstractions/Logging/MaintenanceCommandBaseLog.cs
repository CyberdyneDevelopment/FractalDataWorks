using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Abstractions.Logging;

/// <summary>
/// MessageLogging for <see cref="MaintenanceCommandBase"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATAABSTRACTIONS")]
public static partial class MaintenanceCommandBaseLog<T>
{
    /// <summary>A maintenance command was made.</summary>
    [MessageLogging(EventId = 11291, Level = LogLevel.Trace,
        Message = "[MaintenanceCommandBase] Created maintenance command {commandId} of type '{commandType}'")]
    public static partial IGenericMessage CommandCreated(ILogger<T> logger, Guid commandId, string commandType);

    /// <summary>The first thing wrong with a maintenance command itself, found before any store is reached.</summary>
    [MessageLogging(EventId = 21009, Level = LogLevel.Error,
        Message = "The maintenance command is not sound: {reason}")]
    public static partial IGenericMessage CommandUnsound(ILogger<T> logger, string reason);
}
