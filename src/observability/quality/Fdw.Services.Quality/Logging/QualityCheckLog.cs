using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Logging;

/// <summary>Messages of the checks of data sets (FDW-9497, FDW-9867): the evaluations of the Quality types on the data sets they are attached to.</summary>
/// <remarks>The numbers choose the answer's status (<c>Category = Id / 10000</c>): 12xxx information, 22xxx a refused request (400), 32xxx not found (404),
/// 42xxx a conflict (409), 92xxx internal (500).</remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("QUALITY")]
public static partial class QualityCheckLog<T>
{
    /// <summary>Logs how many checks a read found.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The checks found.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 12013, Level = LogLevel.Debug,
        Message = "The checks of data sets read: {count}")]
    public static partial IGenericMessage ChecksRead(ILogger<T> logger, int count);

    /// <summary>Logs that the evaluations a check of a data set fired were judged.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <param name="judged">The evaluations with rules that were judged.</param>
    /// <param name="fired">The rules that fired.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 12014, Level = LogLevel.Debug,
        Message = "The checks of the data set '{dataSet}' with rules of their own were judged: {judged} judged, {fired} rules fired")]
    public static partial IGenericMessage RulesJudged(ILogger<T> logger, string dataSet, int judged, int fired);

    /// <summary>Logs that an evaluation of a type that checks no data set was asked to run.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="type">Its type.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22022, Level = LogLevel.Warning,
        Message = "The evaluation '{evaluation}' is not run: its type {type} does not check a data set",
        ClientMessage = "The evaluation's type is not one that is run on a data set")]
    public static partial IGenericMessage TypeNotRun(ILogger<T> logger, string evaluation, string type);

    /// <summary>Logs that a run of a subject of a kind nothing is run on was asked for.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind">The subject kind.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22023, Level = LogLevel.Warning,
        Message = "Evaluations are not run on a subject of the kind '{kind}'; a data set is",
        ClientMessage = "Evaluations are run on a data set only")]
    public static partial IGenericMessage KindNotRun(ILogger<T> logger, string kind);

    /// <summary>Logs that the quality domain is registered without the evaluation services its rules are.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 62001, Level = LogLevel.Critical,
        Message = "The quality domain is registered but nothing registered IEvaluationLinks; a check is an evaluation attached to its data set, so register the operations service type (Fdw.Operations, OperationsServiceTypes); the host does not start",
        ClientMessage = "The quality domain needs the operations service type to be registered, and it is not")]
    public static partial IGenericMessage EvaluationsNotRegistered(ILogger<T> logger);

    /// <summary>Logs that no evaluation has an id.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="id">The id.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 32001, Level = LogLevel.Warning,
        Message = "No evaluation has the id {id}, or the caller cannot see it",
        ClientMessage = "The evaluation was not found, or is not visible to the caller")]
    public static partial IGenericMessage EvaluationNotFound(ILogger<T> logger, Guid id);

    /// <summary>Logs that no data set has the id a run or a history read states.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSetId">The id.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 32002, Level = LogLevel.Warning,
        Message = "No data set has the id {dataSetId}, or the caller cannot see it",
        ClientMessage = "The data set was not found, or is not visible to the caller")]
    public static partial IGenericMessage DataSetNotFound(ILogger<T> logger, Guid dataSetId);

    /// <summary>Logs that a data set an evaluation is attached to cannot be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="dataSetId">The data set's id.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 42003, Level = LogLevel.Warning,
        Message = "The evaluation '{evaluation}' is attached to the data set {dataSetId}, which is not current or the caller cannot see it",
        ClientMessage = "The evaluation's data set was not found, or is not visible to the caller")]
    public static partial IGenericMessage DataSetOfEvaluationNotFound(ILogger<T> logger, string evaluation, Guid dataSetId);

    /// <summary>Logs that an evaluation on no data set was asked to run.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 42004, Level = LogLevel.Warning,
        Message = "The evaluation '{evaluation}' is not run: it is attached to no data set",
        ClientMessage = "The evaluation is attached to no data set; attach it first")]
    public static partial IGenericMessage OnNoDataSet(ILogger<T> logger, string evaluation);

    /// <summary>Logs that the evaluator a Quality type built is not a quality evaluator.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="rule">The rule's name.</param>
    /// <param name="evaluator">The evaluator's type.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 92003, Level = LogLevel.Error,
        Message = "The evaluation '{rule}' was built as a {evaluator}, which is not a quality evaluator")]
    public static partial IGenericMessage EvaluatorNotQuality(ILogger<T> logger, string rule, string evaluator);
}
