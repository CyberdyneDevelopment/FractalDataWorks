using System;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>What one run of an evaluation on one data set answered.</summary>
public class EvaluationRunResultResponse
{
    /// <summary>Gets or sets the evaluation.</summary>
    public Guid EvaluationId { get; set; }

    /// <summary>Gets or sets the data set it ran on.</summary>
    public string DataSetName { get; set; } = string.Empty;

    /// <summary>Gets or sets the recorded run; none when the evaluation is disabled and did not run.</summary>
    public Guid? RunId { get; set; }

    /// <summary>Gets or sets the verdict.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets the rows that broke the check.</summary>
    public int FailureCount { get; set; }

    /// <summary>Gets or sets the rows read.</summary>
    public int TotalCount { get; set; }

    /// <summary>Gets or sets when it ran.</summary>
    public DateTime ExecutedAt { get; set; }

    /// <summary>Gets or sets why it could not judge the rows, or did not run.</summary>
    public string? ErrorMessage { get; set; }
}
