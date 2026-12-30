using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>Messages about the right to change a subject's evaluations.</summary>
/// <typeparam name="T">The logging class.</typeparam>
[MessageLoggingTypeCode("EVALUATIONRIGHT")]
public static partial class EvaluationSubjectRightLog<T>
{
    /// <summary>Nothing registered judges the kind.</summary>
    [MessageLogging(EventId = 61960, Level = LogLevel.Error,
        Message = "The evaluations of {kind} {subjectId} are not changed: this host registers nothing that judges who may change them",
        ClientMessage = "This server cannot tell who may change the evaluations of this {kind}.")]
    public static partial IGenericMessage RightUnavailable(ILogger<T> logger, string kind, Guid subjectId);

    /// <summary>Logs that what an evaluation is attached to cannot be read.</summary>
    [MessageLogging(EventId = 61961, Level = LogLevel.Error,
        Message = "Evaluation {evaluationId} is not changed: this host registers nothing that reads what it is attached to",
        ClientMessage = "This server cannot tell who may change this evaluation, so it is not changed. Tell an administrator.")]
    public static partial IGenericMessage AttachmentsNotReadable(ILogger<T> logger, Guid evaluationId);
}
