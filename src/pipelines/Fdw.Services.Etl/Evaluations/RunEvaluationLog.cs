using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>Messages of the reporting of a run's component figures to the evaluations of components (FDW-3865, FDW-9496).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RUNEVALUATION")]
public static partial class RunEvaluationLog<T>
{
    /// <summary>The host runs pipelines but registered no evaluations of components, so the components of its runs could not be judged.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 23004, Level = LogLevel.Critical,
        Message = "The host runs graph pipelines but registered no IEvaluations<ComponentRun>, so the components of a run could not be judged against evaluations; the host does not start", ClientMessage = "The host runs graph pipelines but registered no IEvaluations<ComponentRun>, so the components of a run could not be judged against evaluations; the host does not start")]
    public static partial IGenericMessage EvaluatorNotRegistered(ILogger<T> logger);

    /// <summary>The host runs pipelines but registered no evaluations of pipeline runs, so the end of its runs could not be judged (FDW-9496).</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 23007, Level = LogLevel.Critical,
        Message = "The host runs graph pipelines but registered no IEvaluations<PipelineRun>, so the end of a run could not be judged against evaluations; the host does not start", ClientMessage = "The host runs graph pipelines but registered no IEvaluations<PipelineRun>, so the end of a run could not be judged against evaluations; the host does not start")]
    public static partial IGenericMessage PipelineRunEvaluationsNotRegistered(ILogger<T> logger);

    /// <summary>An evaluation stopped a run.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 23002, Level = LogLevel.Warning, Message = "Pipeline run {executionId} is being stopped by an evaluation: {reason}", ClientMessage = "Pipeline run {executionId} is being stopped by an evaluation")]
    public static partial IGenericMessage RunStoppedByEvaluation(ILogger<T> logger, Guid executionId, string reason);

    /// <summary>A component has no identifier in the run's configuration, so its figures cannot be attached to its evaluations.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="pipeline">The pipeline's name.</param>
    /// <param name="component">The component's name.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 23003, Level = LogLevel.Error,
        Message = "The component '{component}' of the pipeline '{pipeline}' has no identifier in the run's configuration, so its figures are not reported to its evaluations", ClientMessage = "The component '{component}' of the pipeline '{pipeline}' has no identifier in the run's configuration, so its figures are not reported to its evaluations")]
    public static partial IGenericMessage ComponentHasNoId(ILogger<T> logger, string pipeline, string component);

    /// <summary>The evaluator could not judge a component's figures.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="subject">The component's subject name.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 23001, Level = LogLevel.Error, Message = "The figures of {subject} were not judged against its evaluations: {reason}", ClientMessage = "The figures of {subject} were not judged against its evaluations")]
    public static partial IGenericMessage ReportFailed(ILogger<T> logger, string subject, string reason);

    /// <summary>A component evaluated on its own threw instead of answering (FDW-7477).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">What it threw.</param>
    /// <param name="component">The component's name.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 23006, Level = LogLevel.Error, Message = "The component '{component}' threw while it was being evaluated", ClientMessage = "The component '{component}' threw while it was being evaluated")]
    public static partial IGenericMessage ComponentThrew(ILogger<T> logger, Exception exception, string component);

    /// <summary>The wait for a run's component figures to be judged passed its limit, so the figures not yet judged were dropped (FDW-7424).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="pipeline">The pipeline's name.</param>
    /// <param name="dropped">How many component figures were not judged.</param>
    /// <param name="seconds">The limit the pipeline type's EvaluationDrainSeconds states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 23005, Level = LogLevel.Error,
        Message = "{dropped} component figures of the pipeline '{pipeline}' were not judged against evaluations: the evaluation did not finish within the {seconds} seconds EvaluationDrainSeconds states, so the end of the run no longer waits for it", ClientMessage = "{dropped} component figures of the pipeline '{pipeline}' were not judged against evaluations: the evaluation did not finish within the {seconds} seconds EvaluationDrainSeconds states, so the end of the run no longer waits for it")]
    public static partial IGenericMessage FiguresDropped(ILogger<T> logger, string pipeline, long dropped, double seconds);
}
