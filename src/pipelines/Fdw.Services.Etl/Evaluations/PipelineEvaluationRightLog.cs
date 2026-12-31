using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>Messages about the right to change the evaluations of a pipeline.</summary>
/// <typeparam name="T">The logging class.</typeparam>
[MessageLoggingTypeCode("PEVAL")]
public static partial class PipelineEvaluationRightLog<T>
{
    /// <summary>The caller sees no pipeline that is, or holds, the subject.</summary>
    [MessageLogging(EventId = 30960, Level = LogLevel.Warning,
        Message = "The evaluations of {kind} {subjectId} are not changed: no pipeline the caller sees is it or holds it",
        ClientMessage = "There is no {kind} {subjectId}.")]
    public static partial IGenericMessage SubjectNotSeen(ILogger<T> logger, string kind, Guid subjectId);
}
