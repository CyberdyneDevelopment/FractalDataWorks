using System;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Request naming a subject whose evaluations are read (FDW-3948).</summary>
public sealed class SubjectEvaluationsRequest
{
    /// <summary>Gets or sets the kind of subject, a name of EvaluationSubjectKinds, from the route.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject's Id in its domain table, from the route.</summary>
    public Guid SubjectId { get; set; }
}
