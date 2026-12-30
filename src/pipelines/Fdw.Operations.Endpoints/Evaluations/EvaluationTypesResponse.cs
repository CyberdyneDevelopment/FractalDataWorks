using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Every kind of evaluation (FDW-3948).</summary>
public sealed class EvaluationTypesResponse
{
    /// <summary>Gets or sets the kinds, by name.</summary>
    public IReadOnlyList<EvaluationTypeResponse> Types { get; set; } = [];
}
