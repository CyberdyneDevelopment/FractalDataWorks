using System;

namespace Fdw.Operations.Evaluations;

/// <summary>The last judgment of an evaluation on a subject (FDW-9546), as the subject's evaluations route answers it.</summary>
/// <param name="EvaluationId">The evaluation.</param>
/// <param name="JudgedAt">When it was last judged.</param>
/// <param name="Outcome">How the last judgment ended, an option of JudgmentOutcomes: Fired, NotFired or NotJudged.</param>
/// <param name="NotJudgedReason">Why it was not judged, an option of NotJudgedReasons; none when it was judged.</param>
/// <param name="LastFiredAt">When a rule of it last fired on the subject; none when none ever did.</param>
/// <param name="LastFiredPolicyId">The policy the last fire acted through; none when none ever fired.</param>
/// <param name="LastFiredPolicyName">That policy's name as it was then.</param>
public sealed record EvaluationLastJudgment(
    Guid EvaluationId,
    DateTimeOffset JudgedAt,
    string Outcome,
    string? NotJudgedReason,
    DateTimeOffset? LastFiredAt,
    Guid? LastFiredPolicyId,
    string? LastFiredPolicyName);
