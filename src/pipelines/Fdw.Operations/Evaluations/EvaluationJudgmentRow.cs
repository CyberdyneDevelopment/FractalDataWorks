using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// One row of ops.EvaluationJudgment (FDW-9499): the last judgment of one evaluation on one subject, which the subject's evaluations route answers. It is written on every
/// judgment. Property names match the column names exactly.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class EvaluationJudgmentRow
{
    /// <summary>Gets or sets the row's Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the tenant of the subject.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the durable Id of the evaluation.</summary>
    public Guid EvaluationId { get; set; }

    /// <summary>Gets or sets the kind the subject is attached at, an <c>EvaluationSubjectKinds</c> option.</summary>
    public string SubjectKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the Id of the subject.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>Gets or sets when the subject was last judged.</summary>
    public DateTimeOffset JudgedAt { get; set; }

    /// <summary>Gets or sets what the last judgment came to, a <c>JudgmentOutcomes</c> option.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Gets or sets why the last judgment did not judge the subject, a <c>NotJudgedReasons</c> option; none when it did.</summary>
    public string? NotJudgedReason { get; set; }

    /// <summary>Gets or sets when a rule of the evaluation last fired on the subject; none when none has.</summary>
    public DateTimeOffset? LastFiredAt { get; set; }

    /// <summary>Gets or sets the Id of the policy of the rule that last fired; none when none has.</summary>
    public Guid? LastFiredPolicyId { get; set; }

    /// <summary>Gets or sets the name of the policy of the rule that last fired; none when none has.</summary>
    public string? LastFiredPolicyName { get; set; }
}
