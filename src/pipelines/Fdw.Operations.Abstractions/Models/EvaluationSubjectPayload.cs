using System;

namespace Fdw.Operations.Clients.Models;

/// <summary>One subject an evaluation is attached to.</summary>
public sealed class EvaluationSubjectPayload
{
    /// <summary>Gets or sets the kind of the subject.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject.</summary>
    public Guid SubjectId { get; set; }
}
