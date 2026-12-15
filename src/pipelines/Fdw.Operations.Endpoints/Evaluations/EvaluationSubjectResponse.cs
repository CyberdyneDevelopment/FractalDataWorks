using System;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>One subject an evaluation is attached to.</summary>
public sealed class EvaluationSubjectResponse
{
    /// <summary>Gets or sets the kind of the subject.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject.</summary>
    public Guid SubjectId { get; set; }
}
