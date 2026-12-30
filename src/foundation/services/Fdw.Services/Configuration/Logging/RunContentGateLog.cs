using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration.Logging;

/// <summary>Messages of the gate on run content when a host has none.</summary>
/// <typeparam name="T">The logging class.</typeparam>
[MessageLoggingTypeCode("RUNCONTENTGATE")]
public static partial class RunContentGateLog<T>
{
    /// <summary>The host registers no gate.</summary>
    [MessageLogging(EventId = 61980, Level = LogLevel.Error,
        Message = "A {kind} is not changed: this host registers nothing that judges whose rights the change would be run with",
        ClientMessage = "This server cannot save this {kind}: it cannot tell whose rights it would run with.")]
    public static partial IGenericMessage GateUnavailable(ILogger<T> logger, string kind);
}
