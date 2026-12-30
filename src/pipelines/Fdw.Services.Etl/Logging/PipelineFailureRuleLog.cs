using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for the pipeline failure rule (FDW-3864). EventId range: 11330-11331, 60320-60323, 61328-61331, 71320-71330.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ETL")]
public static partial class PipelineFailureRuleLog<T>
{
    /// <summary>Logs that a pipeline passed its failure threshold and was disabled.</summary>
    [MessageLogging(EventId = 11330, Level = LogLevel.Warning, Message = "Pipeline '{pipeline}' failed {count} runs in a row for reasons that are not transient and was disabled by rule {rule} of its evaluations", ClientMessage = "Pipeline '{pipeline}' failed {count} runs in a row for reasons that are not transient and was disabled by rule {rule} of its evaluations")]
    public static partial IGenericMessage Disabled(ILogger<T> logger, string pipeline, int count, int rule);

    /// <summary>Logs a failed run that recorded no failure kind, which the failure rule counts as unclassified.</summary>
    [MessageLogging(EventId = 11331, Level = LogLevel.Warning, Message = "Run {executionId} of pipeline '{pipeline}' failed but recorded no kind of failure; the failure rule counts it as unclassified", ClientMessage = "Run {executionId} of pipeline '{pipeline}' failed but recorded no kind of failure; the failure rule counts it as unclassified")]
    public static partial IGenericMessage RunKindMissing(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs a rule that cannot be judged because the run has no tenant.</summary>
    [MessageLogging(EventId = 60320, Level = LogLevel.Error, Message = "The failure rule of pipeline '{pipeline}' was not judged: the run belongs to no tenant", ClientMessage = "The failure rule of pipeline '{pipeline}' was not judged: the run belongs to no tenant")]
    public static partial IGenericMessage NoTenant(ILogger<T> logger, string pipeline);

    /// <summary>Logs a pipeline's configuration or recent runs that could not be read.</summary>
    [MessageLogging(EventId = 71320, Level = LogLevel.Error, Message = "The failure rule of pipeline '{pipeline}' was not judged: {reason}", ClientMessage = "The failure rule of pipeline '{pipeline}' was not judged")]
    public static partial IGenericMessage NotRead(ILogger<T> logger, string pipeline, string reason);

    /// <summary>Logs a finished run whose row holds no completion time, so its place among the others cannot be known.</summary>
    [MessageLogging(EventId = 91323, Level = LogLevel.Error, Message = "Run {executionId} of pipeline '{pipeline}' ended as {status} but holds no completion time, so the failure rule cannot place it", ClientMessage = "Run {executionId} of pipeline '{pipeline}' ended as {status} but holds no completion time, so the failure rule cannot place it")]
    public static partial IGenericMessage RunTimeMissing(ILogger<T> logger, Guid executionId, string pipeline, string status);

    /// <summary>Logs a failure-rule disable whose record could not be written on the run.</summary>
    [MessageLogging(EventId = 71324, Level = LogLevel.Error, Message = "Pipeline '{pipeline}' was disabled by its failure rule but the record on run {executionId} could not be written: {reason}", ClientMessage = "Pipeline '{pipeline}' was disabled by its failure rule but the record on run {executionId} could not be written")]
    public static partial IGenericMessage DisableRecordNotWritten(ILogger<T> logger, Guid executionId, string pipeline, string reason);

    /// <summary>Logs a pipeline marked as disabled by its failure rule whose record cannot be found on the run.</summary>
    [MessageLogging(EventId = 91325, Level = LogLevel.Error, Message = "Run {executionId} holds no usable record of a failure-rule disable", ClientMessage = "Run {executionId} holds no usable record of a failure-rule disable")]
    public static partial IGenericMessage DisableRecordMissing(ILogger<T> logger, Guid executionId);

    /// <summary>Logs a failure rule that fired for a subject that carries no run, so the record cannot be kept.</summary>
    [MessageLogging(EventId = 60322, Level = LogLevel.Error, Message = "The failure rule of pipeline '{pipeline}' fired without a run to record it on, so the pipeline was not disabled", ClientMessage = "The failure rule of pipeline '{pipeline}' fired without a run to record it on, so the pipeline was not disabled")]
    public static partial IGenericMessage DisableWithoutRun(ILogger<T> logger, string pipeline);

    /// <summary>Logs a firing whose counted failures were not carried in the reported values.</summary>
    [MessageLogging(EventId = 60323, Level = LogLevel.Error, Message = "The failure rule of pipeline '{pipeline}' fired but its reported values carry no readable list of counted failures, so the pipeline was not disabled", ClientMessage = "The failure rule of pipeline '{pipeline}' fired but its reported values carry no readable list of counted failures, so the pipeline was not disabled")]
    public static partial IGenericMessage FailuresNotCarried(ILogger<T> logger, string pipeline);

    /// <summary>Logs the evaluations of a pipeline that could not be judged.</summary>
    [MessageLogging(EventId = 71326, Level = LogLevel.Error, Message = "The evaluations of pipeline '{pipeline}' were not judged after its run: {reason}", ClientMessage = "The evaluations of pipeline '{pipeline}' were not judged after its run")]
    public static partial IGenericMessage NotJudged(ILogger<T> logger, string pipeline, string reason);

    /// <summary>Logs a consequence of a fired evaluation that failed.</summary>
    [MessageLogging(EventId = 71327, Level = LogLevel.Error, Message = "Evaluation '{evaluation}' rule {rule} of pipeline '{pipeline}' fired its policy {policyId} and the policy failed: {reason}", ClientMessage = "Evaluation '{evaluation}' rule {rule} of pipeline '{pipeline}' fired its policy {policyId} and the policy failed")]
    public static partial IGenericMessage ConsequenceFailed(ILogger<T> logger, string evaluation, int rule, string pipeline, Guid policyId, string reason);

    /// <summary>Logs a pipeline that passed its evaluation and could not be disabled.</summary>
    [MessageLogging(EventId = 71321, Level = LogLevel.Error, Message = "Pipeline '{pipeline}' passed its failure threshold and could not be disabled: {reason}", ClientMessage = "Pipeline '{pipeline}' passed its failure threshold and could not be disabled")]
    public static partial IGenericMessage DisableFailed(ILogger<T> logger, string pipeline, string reason);

    /// <summary>Logs that the connection the run history is kept in was never named, so the history of a pipeline cannot be read.</summary>
    [MessageLogging(EventId = 61328, Level = LogLevel.Error, Message = "The host names no operational store, because its PipelineRuns row (hst.PipelineRuns, named for the host) is missing, so the runs of pipeline '{pipeline}' cannot be read", ClientMessage = "The host names no operational store, because its PipelineRuns row (hst.PipelineRuns, named for the host) is missing, so the runs of pipeline '{pipeline}' cannot be read")]
    public static partial IGenericMessage OperationalConnectionNotNamed(ILogger<T> logger, string pipeline);

    /// <summary>Error: a PipelineRun evaluation states an outcome a run is not counted by (FDW-4278, FDW-9496); the evaluation is refused, naming it.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="outcome">The outcome it states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 61330, Level = LogLevel.Error, Message = "The PipelineRun evaluation '{evaluation}' is refused: it states the outcome '{outcome}', which is not an outcome a run is counted by (Failed, TimedOut)", ClientMessage = "The PipelineRun evaluation '{evaluation}' is refused: it states the outcome '{outcome}', which is not an outcome a run is counted by (Failed, TimedOut)")]
    public static partial IGenericMessage CountedOutcomeUnknown(ILogger<T> logger, string evaluation, string outcome);

    /// <summary>Error: a PipelineRun evaluation states no outcome it counts (FDW-9496); none is assumed, so the evaluation is refused.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 61331, Level = LogLevel.Error, Message = "The PipelineRun evaluation '{evaluation}' is refused: it states no outcome it counts; it states at least one of Failed, TimedOut", ClientMessage = "The PipelineRun evaluation '{evaluation}' is refused: it states no outcome it counts; it states at least one of Failed, TimedOut")]
    public static partial IGenericMessage OutcomesNotStated(ILogger<T> logger, string evaluation);

    /// <summary>Logs that the connection a failed component works on could not be found, so the run's failure names none (FDW-4192).</summary>
    [MessageLogging(EventId = 71329, Level = LogLevel.Error, Message = "The connection of failed component '{component}' could not be found, so the run's failure names none: {reason}", ClientMessage = "The connection of failed component '{component}' could not be found, so the run's failure names none")]
    public static partial IGenericMessage FailedConnectionNotResolved(ILogger<T> logger, string component, string reason);
}
