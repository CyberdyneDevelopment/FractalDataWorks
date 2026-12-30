using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>One recorded run of an evaluation on one data set: a row of dq.QualityRuleExecution (FDW-1363, FDW-9867).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class EvaluationRunRecord
{
    /// <summary>Gets or sets the row's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the tenant the check ran for.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the evaluation that was checked.</summary>
    public Guid EvaluationId { get; set; }

    /// <summary>Gets or sets the data set that was read.</summary>
    public string DataSetName { get; set; } = string.Empty;

    /// <summary>Gets or sets the field the rule read.</summary>
    public string? FieldName { get; set; }

    /// <summary>Gets or sets the evaluation's type, a Quality type of EvaluationTypes.</summary>
    public string EvaluationType { get; set; } = string.Empty;

    /// <summary>Gets or sets the severity of what the rule finds.</summary>
    public string Severity { get; set; } = string.Empty;

    /// <summary>Gets or sets the outcome, an option of QualityCheckOutcomes.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Gets or sets when the data set was read.</summary>
    public DateTimeOffset ExecutedAt { get; set; }

    /// <summary>Gets or sets the rows that met the rule.</summary>
    public int PassCount { get; set; }

    /// <summary>Gets or sets the rows that broke the rule.</summary>
    public int FailCount { get; set; }

    /// <summary>Gets or sets the rows the rule did not judge.</summary>
    public int SkipCount { get; set; }

    /// <summary>Gets or sets how long the check took, in milliseconds.</summary>
    public long? ExecutionDurationMs { get; set; }

    /// <summary>Gets or sets why the rule did not judge the rows, when it did not.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Gets or sets when the row was written.</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
