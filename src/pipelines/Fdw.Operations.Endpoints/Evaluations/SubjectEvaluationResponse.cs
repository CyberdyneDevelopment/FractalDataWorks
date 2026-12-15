using System;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>An evaluation attached to a subject (FDW-3948, FDW-9546), with its last judgment on that subject.</summary>
public sealed class SubjectEvaluationResponse
{
    /// <summary>Gets or sets the evaluation's Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the evaluation's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what the evaluation is for.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the evaluation type.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the evaluation is judged.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a rule fires only when its criteria start to hold.</summary>
    public bool FiresOnEntry { get; set; }

    /// <summary>Gets or sets how many rules the evaluation has.</summary>
    public int RuleCount { get; set; }

    /// <summary>Gets or sets its last judgment on the subject; none until it is first judged there.</summary>
    public EvaluationJudgmentResponse? LastJudgment { get; set; }
}
