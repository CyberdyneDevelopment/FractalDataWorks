using System;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>A request for the recorded runs of one evaluation.</summary>
public class EvaluationRunsRequest
{
    /// <summary>Gets or sets the evaluation.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets how many runs are asked for, the newest first.</summary>
    public int Take { get; set; }
}
