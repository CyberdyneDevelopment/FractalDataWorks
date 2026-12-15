using System;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>The last judgment of an evaluation on a subject (FDW-9546), from the operational store.</summary>
public sealed class EvaluationJudgmentResponse
{
    /// <summary>Gets or sets when the evaluation was last judged on the subject.</summary>
    public DateTimeOffset JudgedAt { get; set; }

    /// <summary>Gets or sets how the last judgment ended, an option of JudgmentOutcomes: Fired, NotFired or NotJudged.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Gets or sets why it was not judged, an option of NotJudgedReasons; none when it was judged.</summary>
    public string? NotJudgedReason { get; set; }

    /// <summary>Gets or sets when a rule of it last fired on the subject; none when none ever did.</summary>
    public DateTimeOffset? LastFiredAt { get; set; }

    /// <summary>Gets or sets the Id of the policy the last fire acted through.</summary>
    public Guid? LastFiredPolicyId { get; set; }

    /// <summary>Gets or sets the name of that policy as it was then.</summary>
    public string? LastFiredPolicyName { get; set; }
}
