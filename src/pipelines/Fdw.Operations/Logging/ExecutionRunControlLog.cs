using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Logging;

/// <summary>What the control of runs of any kind reports.</summary>
[ExcludeFromCodeCoverage]
[MessageLoggingTypeCode("RUNCONTROL")]
public static partial class ExecutionRunControlLog
{
    /// <summary>No holder on this host has the run.</summary>
    [MessageLogging(EventId = 41090, Level = LogLevel.Warning,
        Message = "Run {executionId} cannot be told to {action}: this host holds no such run",
        ClientMessage = "The run cannot be told to {action}: it has not started, it has finished, or it is held by another host")]
    public static partial IGenericMessage RunNotHeld(ILogger logger, Guid executionId, string action);
}
