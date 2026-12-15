using System;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Request turning an evaluation on or off (FDW-9546) without restating its configuration.</summary>
public sealed class SetEvaluationEnabledRequest
{
    /// <summary>Gets or sets the evaluation's Id, from the route.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets a value indicating whether the evaluation is judged. A request states it: none is assumed.</summary>
    public bool? IsEnabled { get; set; }
}
