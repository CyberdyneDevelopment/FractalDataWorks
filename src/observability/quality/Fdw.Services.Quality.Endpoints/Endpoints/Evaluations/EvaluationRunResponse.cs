using System;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>One recorded run of an evaluation on one data set.</summary>
public class EvaluationRunResponse
{
    /// <summary>Gets or sets the run.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the evaluation.</summary>
    public Guid EvaluationId { get; set; }

    /// <summary>Gets or sets the data set it ran on.</summary>
    public string DataSetName { get; set; } = string.Empty;

    /// <summary>Gets or sets the field checked; none for a check of the rows as a whole.</summary>
    public string? FieldName { get; set; }

    /// <summary>Gets or sets the evaluation's type.</summary>
    public string EvaluationType { get; set; } = string.Empty;

    /// <summary>Gets or sets the severity.</summary>
    public string Severity { get; set; } = string.Empty;

    /// <summary>Gets or sets the verdict.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Gets or sets when it ran.</summary>
    public DateTimeOffset ExecutedAt { get; set; }

    /// <summary>Gets or sets the rows that met the check.</summary>
    public int PassCount { get; set; }

    /// <summary>Gets or sets the rows that broke it.</summary>
    public int FailCount { get; set; }

    /// <summary>Gets or sets the rows that were not judged.</summary>
    public int SkipCount { get; set; }

    /// <summary>Gets or sets how long it took, in milliseconds.</summary>
    public long? ExecutionDurationMs { get; set; }

    /// <summary>Gets or sets why it could not judge the rows.</summary>
    public string? ErrorMessage { get; set; }
}
