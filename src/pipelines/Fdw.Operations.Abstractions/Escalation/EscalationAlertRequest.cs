using System;

namespace Fdw.Operations.Abstractions.Escalation;

/// <summary>What an evaluation that fired asks of escalation (FDW-3863): to open an alert on the Alert policy its rule refers to.</summary>
/// <param name="TenantId">The tenant the evaluation belongs to.</param>
/// <param name="SubjectKind">What kind of owner fired: Server, Pipeline, Schedule or Component.</param>
/// <param name="SubjectName">The owner's name.</param>
/// <param name="EvaluationName">The evaluation's name.</param>
/// <param name="PolicyId">The Id of the Alert policy to follow (FDW-9493). Required: a rule refers to its policy, none is assumed.</param>
/// <param name="Subject">The one-line subject every level's notification carries.</param>
/// <param name="Message">What the alert says: the body every level's notification carries. A caller that has detail lines (the last failures, one to a line) puts them here, one to a line.</param>
public sealed record EscalationAlertRequest(
    Guid TenantId, string SubjectKind, string SubjectName, string EvaluationName, Guid PolicyId, string Subject, string Message);
