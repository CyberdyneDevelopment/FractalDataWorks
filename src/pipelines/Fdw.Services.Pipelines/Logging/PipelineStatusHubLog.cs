using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Logging;

/// <summary>
/// MessageLogging for the pipeline status hub.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINES")]
public static partial class PipelineStatusHubLog<T>
{
    /// <summary>Logs a join refused because the run could not be read.</summary>
    [MessageLogging(EventId = 91009, Level = LogLevel.Warning, Message = "A connection may not follow run {executionId}: the run could not be read: {reason}", ClientMessage = "A connection may not follow run {executionId}: the run could not be read")]
    public static partial IGenericMessage ExecutionNotRead(ILogger<T> logger, Guid executionId, string reason);
}
