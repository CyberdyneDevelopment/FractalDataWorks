using System;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Evaluations;

/// <summary>One judgment of one evaluation on one subject (FDW-9499), as the runner keeps it.</summary>
/// <param name="TenantId">The tenant of the subject.</param>
/// <param name="EvaluationId">The durable Id of the evaluation.</param>
/// <param name="SubjectKind">The kind the subject is attached at.</param>
/// <param name="SubjectId">The Id of the subject.</param>
/// <param name="JudgedAt">When it was judged.</param>
/// <param name="Outcome">What it came to.</param>
/// <param name="NotJudged">Why it was not judged; none when it was.</param>
/// <param name="Fired">The rule's policy that fired, by Id and name; none when no rule fired.</param>
internal sealed record EvaluationJudgment(
    Guid TenantId, Guid EvaluationId, string SubjectKind, Guid SubjectId, DateTimeOffset JudgedAt, IJudgmentOutcome Outcome, INotJudgedReason? NotJudged,
    (Guid PolicyId, string PolicyName)? Fired);
