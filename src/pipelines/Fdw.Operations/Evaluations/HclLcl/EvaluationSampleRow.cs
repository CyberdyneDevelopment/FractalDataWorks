using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>A row of ops.EvaluationSample (FDW-9501): one value of a fact an HCL-LCL evaluation measured on a subject.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class EvaluationSampleRow
{
    /// <summary>Gets or sets the sample's Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the subject's tenant.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the evaluation.</summary>
    public Guid EvaluationId { get; set; }

    /// <summary>Gets or sets the kind of subject.</summary>
    public string SubjectKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>Gets or sets the fact measured.</summary>
    public string Fact { get; set; } = string.Empty;

    /// <summary>Gets or sets the value, as a number.</summary>
    public double Value { get; set; }

    /// <summary>Gets or sets the moment of what was judged.</summary>
    public DateTimeOffset MeasuredAt { get; set; }

    /// <summary>Gets or sets the run that reported it.</summary>
    public Guid? RunId { get; set; }

    /// <summary>Gets or sets when the row was written.</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
