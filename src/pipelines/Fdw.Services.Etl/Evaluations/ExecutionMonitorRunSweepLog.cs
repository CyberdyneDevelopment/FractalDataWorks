using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// MessageLogging for the sweep that judges the pipelines ExecutionMonitor evaluations watch (FDW-9502).
/// EventId range: 22171-22176 and 92170-92174.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("EMRUN")]
public static partial class ExecutionMonitorRunSweepLog<T>
{
    /// <summary>Logs a pass of the run sweep: how many pipelines it judged.</summary>
    [MessageLogging(EventId = 22171, Level = LogLevel.Trace, Message = "The run sweep judged {judged} of the {watched} pipelines ExecutionMonitor evaluations watch")]
    public static partial IGenericMessage PassJudged(ILogger<T> logger, int judged, int watched);

    /// <summary>Logs a watched pipeline whose row is gone: an evaluation is still attached to it, so there is nothing to judge.</summary>
    [MessageLogging(EventId = 22172, Level = LogLevel.Warning, Message = "Pipeline {pipelineId} is watched by an ExecutionMonitor evaluation but has no row; the sweep does not judge it", ClientMessage = "Pipeline {pipelineId} is watched by an ExecutionMonitor evaluation but has no row; the sweep does not judge it")]
    public static partial IGenericMessage PipelineGone(ILogger<T> logger, Guid pipelineId);

    /// <summary>Logs a pass that could not read the pipelines to judge.</summary>
    [MessageLogging(EventId = 92170, Level = LogLevel.Error, Message = "The run sweep could not read the pipelines ExecutionMonitor evaluations watch: {reason}", ClientMessage = "The run sweep could not read the pipelines ExecutionMonitor evaluations watch")]
    public static partial IGenericMessage WatchedNotRead(ILogger<T> logger, string? reason);

    /// <summary>Logs a watched pipeline whose row or runs could not be read.</summary>
    [MessageLogging(EventId = 92171, Level = LogLevel.Error, Message = "The run sweep could not read pipeline {pipelineId} or its runs: {reason}", ClientMessage = "The run sweep could not read pipeline {pipelineId} or its runs")]
    public static partial IGenericMessage PipelineNotRead(ILogger<T> logger, Guid pipelineId, string? reason);

    /// <summary>Logs a pipeline the evaluations did not judge.</summary>
    [MessageLogging(EventId = 92172, Level = LogLevel.Error, Message = "The ExecutionMonitor evaluations of pipeline '{pipeline}' did not judge it: {reason}", ClientMessage = "The ExecutionMonitor evaluations of pipeline '{pipeline}' did not judge it")]
    public static partial IGenericMessage PipelineNotJudged(ILogger<T> logger, string pipeline, string? reason);

    /// <summary>Logs a pipeline whose judgment threw; the sweep goes on with the next one.</summary>
    [MessageLogging(EventId = 92173, Level = LogLevel.Error, Message = "Judging pipeline {pipelineId} on the run sweep failed", ClientMessage = "Judging pipeline {pipelineId} on the run sweep failed")]
    public static partial IGenericMessage PipelineJudgmentFailed(ILogger<T> logger, Exception ex, Guid pipelineId);
}
