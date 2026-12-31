using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// Messages of the content of a pipeline and its fingerprint (FDW-11040).
/// EventId range: 10870, 60870-60875.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINECONTENT")]
public static partial class PipelineContentLog<T>
{
    /// <summary>Logs a closure that was read.</summary>
    [MessageLogging(EventId = 10870, Level = LogLevel.Debug,
        Message = "Pipeline '{pipeline}' and what it starts hold {count} pipelines and transformations")]
    public static partial IGenericMessage ClosureRead(ILogger<T> logger, string pipeline, int count);

    /// <summary>Logs a member that the content form cannot hold.</summary>
    [MessageLogging(EventId = 60870, Level = LogLevel.Error,
        Message = "The content of '{type}' cannot be compared: member '{member}' has the type '{memberType}'",
        ClientMessage = "The pipeline cannot be checked for changes, so it is not run. Tell an administrator.")]
    public static partial IGenericMessage MemberNotComparable(ILogger<T> logger, string type, string member, string memberType);

    /// <summary>Logs a pipeline whose implementation holds no graph.</summary>
    [MessageLogging(EventId = 60871, Level = LogLevel.Error,
        Message = "What pipeline '{pipeline}' starts cannot be read: its implementation '{implementation}' holds no graph",
        ClientMessage = "What pipeline '{pipeline}' starts cannot be read, so it is not run. Tell an administrator.")]
    public static partial IGenericMessage NoGraph(ILogger<T> logger, string pipeline, string implementation);

    /// <summary>Logs a run refused because what it would run changed since it was started.</summary>
    [MessageLogging(EventId = 60872, Level = LogLevel.Warning,
        Message = "'{subject}' cannot run: {kind} '{name}' is not what it was when the run was started. The person who started the run starts it again",
        ClientMessage = "'{subject}' cannot run: {kind} '{name}' changed after the run was started. Start it again.")]
    public static partial IGenericMessage RunContentChanged(ILogger<T> logger, string subject, string kind, string name);

    /// <summary>Logs a run that carries rights and no record of the content they were given for.</summary>
    [MessageLogging(EventId = 60873, Level = LogLevel.Error,
        Message = "'{subject}' cannot run: the run carries a person or roles and no record of the content they were given for. The person starts it again; if that is refused too, an operator checks that the host that starts it reads the content of pipelines",
        ClientMessage = "'{subject}' cannot run: the run holds no record of what it was allowed to run. Start it again; if it is refused again, tell an administrator.")]
    public static partial IGenericMessage RunContentNotRecorded(ILogger<T> logger, string subject);

    /// <summary>Logs a kept question whose continuation changed since it was asked.</summary>
    [MessageLogging(EventId = 60874, Level = LogLevel.Warning,
        Message = "Answer request '{requestId}' is not answered: {kind} '{name}' changed after the question was asked. The person starts the pipeline again",
        ClientMessage = "This question can no longer be answered: {kind} '{name}' changed after it was asked. Start the pipeline again.")]
    public static partial IGenericMessage AnswerContinuationChanged(ILogger<T> logger, Guid requestId, string kind, string name);

    /// <summary>Logs a data set whose kind this host does not hold.</summary>
    [MessageLogging(EventId = 60875, Level = LogLevel.Error,
        Message = "What data set '{dataSet}' applies cannot be read: its kind '{implementation}' is not one this host holds. An operator registers the kind in this host",
        ClientMessage = "What a data set of this pipeline applies cannot be read, so it is not run. Tell an administrator.")]
    public static partial IGenericMessage DataSetKindNotHeld(ILogger<T> logger, string dataSet, string implementation);
}
