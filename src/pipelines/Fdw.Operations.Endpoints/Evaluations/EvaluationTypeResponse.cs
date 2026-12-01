using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>A kind of evaluation (FDW-3948): the subject it is attached to and the values a rule of it may name.</summary>
public sealed class EvaluationTypeResponse
{
    /// <summary>Gets or sets the type's name, which an evaluation states as its type.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what the evaluation judges.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the kind of subject an evaluation of this type is attached to: Pipeline, Component, Connection, Schedule or DataSet.</summary>
    public string SubjectKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the parameters an evaluation of this type takes; an evaluation states them, and the type says which are required.</summary>
    public IReadOnlyList<EvaluationParameterResponse> Parameters { get; set; } = [];

    /// <summary>Gets or sets the values the subject reports; a rule criteria names only these.</summary>
    public IReadOnlyList<EvaluationFieldResponse> Fields { get; set; } = [];
}
