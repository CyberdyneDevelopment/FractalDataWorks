using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// MessageLogging for the evaluation evaluator (FDW-3936). EventIds: 11030-11034 (judged, matched, not measured, none attached, loaded), 21009-21011 (a rule that names something that is not there, a subject of another kind than its evaluator judges),
/// 71008-71009 (a consequence or the evaluations that could not be used).
/// </summary>
[MessageLoggingTypeCode("EVALUATION")]
public static partial class EvaluationLog
{
    /// <summary>Logs a subject judged.</summary>
    [MessageLogging(EventId = 11030, Level = LogLevel.Information, Message = "{subjectKind} '{subjectName}' reported its values: {judged} evaluation(s) judged, {fired} rule(s) fired, {notMeasured} not measured")]
    public static partial IGenericMessage Judged(ILogger logger, string subjectKind, string subjectName, int judged, int fired, int notMeasured);

    /// <summary>Logs a rule that matched.</summary>
    [MessageLogging(EventId = 11031, Level = LogLevel.Warning, Message = "Rule {ruleNumber} of evaluation '{evaluation}' matched and fires {escalation}: {reason}")]
    public static partial IGenericMessage RuleMatched(ILogger logger, string evaluation, int ruleNumber, string escalation, string reason);

    /// <summary>Logs a rule that was not judged.</summary>
    [MessageLogging(EventId = 11032, Level = LogLevel.Information, Message = "Rule {ruleNumber} of evaluation '{evaluation}' was not judged: {subjectKind} '{subjectName}' reported no value for {fields}")]
    public static partial IGenericMessage RuleNotMeasured(ILogger logger, string evaluation, int ruleNumber, string subjectKind, string subjectName, string fields);

    /// <summary>Logs the evaluations read for a subject.</summary>
    [MessageLogging(EventId = 11034, Level = LogLevel.Trace, Message = "{subjectKind} '{subjectName}' has {count} evaluation(s) attached")]
    public static partial IGenericMessage EvaluationsLoaded(ILogger logger, string subjectKind, string subjectName, int count);

    /// <summary>Logs a subject with no evaluation.</summary>
    [MessageLogging(EventId = 11033, Level = LogLevel.Trace, Message = "{subjectKind} '{subjectName}' has no evaluation attached, so it is not judged")]
    public static partial IGenericMessage NoEvaluation(ILogger logger, string subjectKind, string subjectName);

    /// <summary>Logs a rule that fires a consequence that does not exist.</summary>
    [MessageLogging(EventId = 21009, Level = LogLevel.Error, Message = "Rule {ruleNumber} of evaluation '{evaluation}' names the consequence '{escalation}', which is not one of the escalation types")]
    public static partial IGenericMessage EscalationUnknown(ILogger logger, string evaluation, int ruleNumber, string escalation);

    /// <summary>Logs a subject given to the evaluator of another kind of subject.</summary>
    [MessageLogging(EventId = 21011, Level = LogLevel.Error, Message = "The evaluator for {expected} subjects was given the {subjectKind} '{subjectName}', so it was not judged")]
    public static partial IGenericMessage SubjectKindRefused(ILogger logger, string expected, string subjectKind, string subjectName);

    /// <summary>Logs an evaluation that cannot be read.</summary>
    [MessageLogging(EventId = 71008, Level = LogLevel.Error, Message = "The evaluations of {subjectKind} '{subjectName}' could not be read: {reason}")]
    public static partial IGenericMessage EvaluationsNotRead(ILogger logger, string subjectKind, string subjectName, string? reason);

    /// <summary>Logs a consequence that failed.</summary>
    [MessageLogging(EventId = 71009, Level = LogLevel.Error, Message = "The {escalation} consequence of rule {ruleNumber} of evaluation '{evaluation}' failed: {reason}")]
    public static partial IGenericMessage ConsequenceFailed(ILogger logger, string escalation, int ruleNumber, string evaluation, string? reason);

    /// <summary>Logs an evaluation attached to a subject.</summary>
    [MessageLogging(EventId = 11060, Level = LogLevel.Information, Message = "Evaluation '{evaluation}' was attached to {subjectKind} {subjectId}")]
    public static partial IGenericMessage EvaluationAttached(ILogger logger, string evaluation, string subjectKind, Guid subjectId);

    /// <summary>Logs an evaluation detached from a subject.</summary>
    [MessageLogging(EventId = 11061, Level = LogLevel.Information, Message = "Evaluation '{evaluation}' was detached from {subjectKind} {subjectId}")]
    public static partial IGenericMessage EvaluationDetached(ILogger logger, string evaluation, string subjectKind, Guid subjectId);

    /// <summary>Logs that the evaluation links of removed subjects are being released.</summary>
    [MessageLogging(EventId = 11062, Level = LogLevel.Information, Message = "Releasing the evaluations of {count} removed {subjectKind} subjects")]
    public static partial IGenericMessage SubjectLinksReleasing(ILogger logger, int count, string subjectKind);
}
