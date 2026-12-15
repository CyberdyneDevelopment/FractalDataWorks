using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>A kind of subject an evaluation is attached to (FDW-9546), with the evaluation types that can be attached there.</summary>
public sealed class EvaluationSubjectKindResponse
{
    /// <summary>Gets or sets the kind's name, an option of EvaluationSubjectKinds: what the subject routes state as {Kind}.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the names of the evaluation types an evaluation attached at this kind can be of.</summary>
    public IReadOnlyList<string> Types { get; set; } = [];
}
