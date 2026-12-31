using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// MessageLogging for the evaluation evaluator (FDW-3936). EventIds: 11030-11034 (judged, matched, not measured, none attached, loaded), 21009-21011 (a rule that names something that is not there, a subject of another kind than its evaluator judges),
/// 71008-71009 (a consequence or the evaluations that could not be used).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("EVALUATION")]
public static partial class EvaluationLog<T>
{
    /// <summary>Logs a subject judged.</summary>
    [MessageLogging(EventId = 11030, Level = LogLevel.Information, Message = "{subjectKind} '{subjectName}' reported its values: {judged} evaluation(s) judged, {fired} rule(s) fired, {notMeasured} not measured")]
    public static partial IGenericMessage Judged(ILogger<T> logger, string subjectKind, string subjectName, int judged, int fired, int notMeasured);

    /// <summary>Logs a rule that matched.</summary>
    [MessageLogging(EventId = 11031, Level = LogLevel.Warning, Message = "Rule {ruleNumber} of evaluation '{evaluation}' matched and fires the {policyType} policy '{policy}': {reason}", ClientMessage = "Rule {ruleNumber} of evaluation '{evaluation}' matched and fires the {policyType} policy '{policy}'")]
    public static partial IGenericMessage RuleMatched(ILogger<T> logger, string evaluation, int ruleNumber, string policyType, string policy, string reason);

    /// <summary>Logs a rule that was not judged.</summary>
    [MessageLogging(EventId = 11032, Level = LogLevel.Information, Message = "Rule {ruleNumber} of evaluation '{evaluation}' was not judged: {subjectKind} '{subjectName}' reported no value for {fields}")]
    public static partial IGenericMessage RuleNotMeasured(ILogger<T> logger, string evaluation, int ruleNumber, string subjectKind, string subjectName, string fields);

    /// <summary>Logs the evaluations read for a subject.</summary>
    [MessageLogging(EventId = 11034, Level = LogLevel.Trace, Message = "{subjectKind} '{subjectName}' has {count} evaluation(s) attached")]
    public static partial IGenericMessage EvaluationsLoaded(ILogger<T> logger, string subjectKind, string subjectName, int count);

    /// <summary>Logs a subject with no evaluation.</summary>
    [MessageLogging(EventId = 11033, Level = LogLevel.Trace, Message = "{subjectKind} '{subjectName}' has no evaluation attached, so it is not judged")]
    public static partial IGenericMessage NoEvaluation(ILogger<T> logger, string subjectKind, string subjectName);

    /// <summary>Logs a subject given to the evaluator of another kind of subject.</summary>
    [MessageLogging(EventId = 21011, Level = LogLevel.Error, Message = "The evaluator for {expected} subjects was given the {subjectKind} '{subjectName}', so it was not judged", ClientMessage = "The evaluator for {expected} subjects was given the {subjectKind} '{subjectName}', so it was not judged")]
    public static partial IGenericMessage SubjectKindRefused(ILogger<T> logger, string expected, string subjectKind, string subjectName);

    /// <summary>Logs an evaluation that cannot be read.</summary>
    [MessageLogging(EventId = 71008, Level = LogLevel.Error, Message = "The evaluations of {subjectKind} '{subjectName}' could not be read: {reason}", ClientMessage = "The evaluations of {subjectKind} '{subjectName}' could not be read")]
    public static partial IGenericMessage EvaluationsNotRead(ILogger<T> logger, string subjectKind, string subjectName, string? reason);

    /// <summary>Logs a consequence that failed.</summary>
    [MessageLogging(EventId = 71009, Level = LogLevel.Error, Message = "The policy {policyId} of rule {ruleNumber} of evaluation '{evaluation}' failed: {reason}", ClientMessage = "The policy {policyId} of rule {ruleNumber} of evaluation '{evaluation}' failed")]
    public static partial IGenericMessage ConsequenceFailed(ILogger<T> logger, Guid policyId, int ruleNumber, string evaluation, string? reason);

    /// <summary>Logs an evaluation attached to a subject.</summary>
    [MessageLogging(EventId = 11060, Level = LogLevel.Information, Message = "Evaluation '{evaluation}' was attached to {subjectKind} {subjectId}")]
    public static partial IGenericMessage EvaluationAttached(ILogger<T> logger, string evaluation, string subjectKind, Guid subjectId);

    /// <summary>Logs an evaluation detached from a subject.</summary>
    [MessageLogging(EventId = 11061, Level = LogLevel.Information, Message = "Evaluation '{evaluation}' was detached from {subjectKind} {subjectId}")]
    public static partial IGenericMessage EvaluationDetached(ILogger<T> logger, string evaluation, string subjectKind, Guid subjectId);

    /// <summary>Logs that the evaluation links of removed subjects are being released.</summary>
    [MessageLogging(EventId = 11062, Level = LogLevel.Information, Message = "Releasing the evaluations of {count} removed {subjectKind} subjects")]
    public static partial IGenericMessage SubjectLinksReleasing(ILogger<T> logger, int count, string subjectKind);

    /// <summary>Logs an evaluator built from an evaluation's configuration (FDW-9499).</summary>
    [MessageLogging(EventId = 11278, Level = LogLevel.Debug, Message = "Built the {type} evaluator of the evaluation '{evaluation}' ({evaluationId})")]
    public static partial IGenericMessage EvaluatorBuilt(ILogger<T> logger, string type, string evaluation, Guid evaluationId);

    /// <summary>Logs an evaluation whose evaluator could not judge a subject (FDW-9499): neither a fire nor a clear.</summary>
    [MessageLogging(EventId = 11279, Level = LogLevel.Warning, Message = "The evaluation '{evaluation}' did not judge {subjectKind} '{subjectName}' ({reason}): {detail}", ClientMessage = "The evaluation '{evaluation}' did not judge {subjectKind} '{subjectName}'")]
    public static partial IGenericMessage EvaluationNotJudged(ILogger<T> logger, string evaluation, string subjectKind, string subjectName, string reason, string detail);

    /// <summary>Logs a rule that fires on entry whose entry was already open (FDW-9499): it held before, so it does not fire again.</summary>
    [MessageLogging(EventId = 11280, Level = LogLevel.Warning, Message = "Rule {ruleNumber} of evaluation '{evaluation}' still holds on {subjectKind} {subjectId}; its entry is open, so it does not fire again", ClientMessage = "Rule {ruleNumber} of evaluation '{evaluation}' still holds on {subjectKind} {subjectId}; its entry is open, so it does not fire again")]
    public static partial IGenericMessage EntryAlreadyOpen(ILogger<T> logger, string evaluation, int ruleNumber, string subjectKind, Guid subjectId);

    /// <summary>Logs a rule that fires on entry whose criteria stopped holding (FDW-9499): its entry is closed, so it fires again when they hold again.</summary>
    [MessageLogging(EventId = 11281, Level = LogLevel.Debug, Message = "Rule {ruleNumber} of evaluation '{evaluation}' stopped holding on {subjectKind} {subjectId}; its entry is closed")]
    public static partial IGenericMessage EntryLeft(ILogger<T> logger, string evaluation, int ruleNumber, string subjectKind, Guid subjectId);

    /// <summary>Logs the judgment of an evaluation on a subject kept (FDW-9499).</summary>
    [MessageLogging(EventId = 11282, Level = LogLevel.Debug, Message = "Kept the judgment of evaluation {evaluationId} on {subjectKind} {subjectId}: {outcome}")]
    public static partial IGenericMessage JudgmentKept(ILogger<T> logger, Guid evaluationId, string subjectKind, Guid subjectId, string outcome);

    /// <summary>Logs the last judgments on a subject read for the subject's evaluations route (FDW-9546).</summary>
    [MessageLogging(EventId = 11284, Level = LogLevel.Debug, Message = "Read the last judgment of {count} evaluation(s) on {subjectKind} {subjectId}")]
    public static partial IGenericMessage JudgmentsRead(ILogger<T> logger, string subjectKind, Guid subjectId, int count);

    /// <summary>
    /// Logs an attached evaluation left out of a judgment because its type does not judge the subject (FDW-9499): a pipeline, a schedule or a server holds evaluations of more
    /// than one subject, and each judgment takes only those of its own.
    /// </summary>
    [MessageLogging(EventId = 21071, Level = LogLevel.Debug, Message = "The evaluation '{evaluation}' ({type}) does not judge {subjectType}; it is left out of this judgment of {subjectKind} '{subjectName}'")]
    public static partial IGenericMessage EvaluationOfAnotherSubject(ILogger<T> logger, string evaluation, string type, string subjectType, string subjectKind, string subjectName);

    /// <summary>Logs a rule that fires on entry whose entry was opened (FDW-9499).</summary>
    [MessageLogging(EventId = 11283, Level = LogLevel.Debug, Message = "Rule {ruleNumber} of evaluation '{evaluation}' started to hold on {subjectKind} {subjectId}; its entry is open")]
    public static partial IGenericMessage EntryEntered(ILogger<T> logger, string evaluation, int ruleNumber, string subjectKind, Guid subjectId);

    /// <summary>Logs an entry that could not be kept (FDW-9499): the rule is not fired, so a rule is never fired twice for one entry.</summary>
    [MessageLogging(EventId = 71053, Level = LogLevel.Error, Message = "The entry of rule {ruleNumber} of evaluation '{evaluation}' on {subjectKind} {subjectId} could not be kept: {reason}", ClientMessage = "The entry of rule {ruleNumber} of evaluation '{evaluation}' on {subjectKind} {subjectId} could not be kept")]
    public static partial IGenericMessage EntryNotKept(ILogger<T> logger, string evaluation, int ruleNumber, string subjectKind, Guid subjectId, string? reason);

    /// <summary>Logs a judgment that could not be kept (FDW-9499).</summary>
    [MessageLogging(EventId = 71054, Level = LogLevel.Error, Message = "The judgment of evaluation {evaluationId} on {subjectKind} {subjectId} could not be kept: {reason}", ClientMessage = "The judgment of evaluation {evaluationId} on {subjectKind} {subjectId} could not be kept")]
    public static partial IGenericMessage JudgmentNotKept(ILogger<T> logger, Guid evaluationId, string subjectKind, Guid subjectId, string? reason);

    /// <summary>Logs an evaluation type whose factory built an evaluator of other subjects than the type declares it judges (FDW-9499): the type is wrong, not the evaluation.</summary>
    [MessageLogging(EventId = 71055, Level = LogLevel.Error, Message = "The {type} type declares it judges the subject {subject}, and its factory built for the evaluation '{evaluation}' an evaluator that does not", ClientMessage = "The {type} type declares it judges the subject {subject}, and its factory built for the evaluation '{evaluation}' an evaluator that does not")]
    public static partial IGenericMessage EvaluatorNotOfSubject(ILogger<T> logger, string type, string subject, string evaluation);

    /// <summary>Logs a host whose operational store is not stated, so no entry or judgment can be kept (FDW-9499).</summary>
    [MessageLogging(EventId = 71056, Level = LogLevel.Error, Message = "No operational store is stated, so the {what} of evaluations cannot be kept or read", ClientMessage = "No operational store is stated, so the {what} of evaluations cannot be kept or read")]
    public static partial IGenericMessage EvaluationStoreNotStated(ILogger<T> logger, string what);

    /// <summary>Logs the entries or judgments that could not be read (FDW-9499).</summary>
    [MessageLogging(EventId = 71057, Level = LogLevel.Error, Message = "The {what} of evaluations could not be read: {reason}", ClientMessage = "The {what} of evaluations could not be read")]
    public static partial IGenericMessage EvaluationStoreNotRead(ILogger<T> logger, string what, string? reason);

    /// <summary>Logs that the sample an HCL-LCL evaluation measured could not be kept (FDW-9501); the measurement fails.</summary>
    [MessageLogging(EventId = 71058, Level = LogLevel.Error, Message = "The sample of {fact} of evaluation {evaluationId} on {subjectKind} {subjectId} could not be kept: {reason}", ClientMessage = "The sample of {fact} of evaluation {evaluationId} on {subjectKind} {subjectId} could not be kept")]
    public static partial IGenericMessage SampleNotKept(ILogger<T> logger, Guid evaluationId, string subjectKind, Guid subjectId, string fact, string? reason);

    /// <summary>Logs that the samples past the number a host keeps could not be removed (FDW-9501); the measurement fails.</summary>
    [MessageLogging(EventId = 71059, Level = LogLevel.Error, Message = "The samples of {fact} of evaluation {evaluationId} on {subjectKind} {subjectId} past the newest {kept} could not be removed: {reason}", ClientMessage = "The samples of {fact} of evaluation {evaluationId} on {subjectKind} {subjectId} past the newest {kept} could not be removed")]
    public static partial IGenericMessage SamplesNotTrimmed(ILogger<T> logger, Guid evaluationId, string subjectKind, Guid subjectId, string fact, int kept, string? reason);

    /// <summary>
    /// Logs the serializer's own text for a member of an evaluation's configuration it could not read (FDW-9608). It names CLR types and positions and can repeat the
    /// value stated, so it goes to the server log only; the caller is refused with the member (OPERATIONS-20020).
    /// </summary>
    [MessageLogging(EventId = 11285, Level = LogLevel.Debug, Message = "The member {member} of evaluation '{evaluation}' could not be read: {detail}")]
    public static partial IGenericMessage ConfigurationMemberNotBound(ILogger<T> logger, string evaluation, string member, string detail);

    /// <summary>Logs what a Date evaluation measured (FDW-9500): where the moment of what is judged falls against the evaluation's moment.</summary>
    [MessageLogging(EventId = 11286, Level = LogLevel.Trace, Message = "Evaluation '{evaluation}' measured {at} as {relation} {moment} in {timeZone} at the granularity {granularity}")]
    public static partial IGenericMessage DateMeasured(ILogger<T> logger, string evaluation, DateTimeOffset at, string relation, DateTimeOffset moment, string timeZone, string granularity);

    /// <summary>Logs what a DateWindow evaluation measured (FDW-9500): whether the moment of what is judged is inside the occurrence that holds it, or before the next.</summary>
    [MessageLogging(EventId = 11287, Level = LogLevel.Trace, Message = "Evaluation '{evaluation}' measured {at}: inside {inside}, occurrence {windowStart} to {windowEnd} in {timeZone}")]
    public static partial IGenericMessage DateWindowMeasured(ILogger<T> logger, string evaluation, DateTimeOffset at, bool inside, DateTimeOffset windowStart, DateTimeOffset windowEnd, string timeZone);

    /// <summary>Logs what an HCL-LCL evaluation measured (FDW-9501): the value of its fact against its control limits.</summary>
    [MessageLogging(EventId = 11288, Level = LogLevel.Trace, Message = "Evaluation '{evaluation}' measured {value} on {subjectId}: limits {lowLimit} to {highLimit} from {samples} samples, outside {outside}")]
    public static partial IGenericMessage HclLclMeasured(ILogger<T> logger, string evaluation, Guid subjectId, double value, double? lowLimit, double? highLimit, int samples, bool outside);

    /// <summary>Logs that an HCL-LCL evaluation with computed limits did not judge, because fewer samples are kept than it needs (FDW-9501).</summary>
    [MessageLogging(EventId = 11289, Level = LogLevel.Warning, Message = "Evaluation '{evaluation}' did not judge {subjectKind} {subjectId}: {samples} samples of {fact} are kept and it needs {needed}", ClientMessage = "Evaluation '{evaluation}' did not judge {subjectKind} {subjectId}: {samples} samples of {fact} are kept and it needs {needed}")]
    public static partial IGenericMessage SamplesTooFew(ILogger<T> logger, string evaluation, string subjectKind, Guid subjectId, string fact, int samples, int needed);

    /// <summary>Logs the samples of an HCL-LCL evaluation removed past the number a host keeps (FDW-9501).</summary>
    [MessageLogging(EventId = 11291, Level = LogLevel.Trace, Message = "Removed {removed} samples of {fact} of evaluation {evaluationId} on {subjectKind} {subjectId}")]
    public static partial IGenericMessage SamplesTrimmed(ILogger<T> logger, Guid evaluationId, string subjectKind, Guid subjectId, string fact, int removed);

    /// <summary>Logs what an ExecutionMonitor evaluation measured (FDW-9502): whether a run or fire was late, a run overran, a run or fire was missing, and the occurrence.</summary>
    [MessageLogging(EventId = 11292, Level = LogLevel.Trace, Message = "Evaluation '{evaluation}' measured {subjectKind} {subjectId}: {running} running, late {late}, overrun {overrun}, missing {missing}, occurrence '{occurrence}'")]
    public static partial IGenericMessage ExecutionMonitorMeasured(
        ILogger<T> logger, string evaluation, string subjectKind, Guid subjectId, int running, bool? late, bool? overrun, bool? missing, string occurrence);

    /// <summary>Logs that an ExecutionMonitor evaluation with a History expectation did not judge, because fewer runs have ended than it needs (FDW-9502).</summary>
    [MessageLogging(EventId = 11293, Level = LogLevel.Warning, Message = "Evaluation '{evaluation}' did not judge {subjectKind} {subjectId}: {runs} runs have ended and it needs {needed}", ClientMessage = "Evaluation '{evaluation}' did not judge {subjectKind} {subjectId}: {runs} runs have ended and it needs {needed}")]
    public static partial IGenericMessage ExecutionHistoryTooShort(ILogger<T> logger, string evaluation, string subjectKind, Guid subjectId, int runs, int needed);

    /// <summary>Logs a link of an ExecutionMonitor evaluation that has no tenant (FDW-9502): a sweep judges each subject under its link's tenant, so it does not judge this one.</summary>
    [MessageLogging(EventId = 11294, Level = LogLevel.Warning, Message = "Evaluation {evaluationId} is attached to {subjectKind} {subjectId} by a link with no tenant; the sweep does not judge it", ClientMessage = "Evaluation {evaluationId} is attached to {subjectKind} {subjectId} by a link with no tenant; the sweep does not judge it")]
    public static partial IGenericMessage ExecutionMonitorLinkHasNoTenant(ILogger<T> logger, Guid evaluationId, string subjectKind, Guid subjectId);

    /// <summary>Logs the subjects of one kind the ExecutionMonitor evaluations watch (FDW-9502), as a sweep reads them.</summary>
    [MessageLogging(EventId = 11295, Level = LogLevel.Debug, Message = "{evaluations} enabled ExecutionMonitor evaluations watch {subjects} {subjectKind} subjects")]
    public static partial IGenericMessage ExecutionMonitorSubjectsRead(ILogger<T> logger, int evaluations, int subjects, string subjectKind);
}
