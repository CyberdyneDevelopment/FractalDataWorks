using System;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>One value of a fact an HCL-LCL evaluation measured on a subject (FDW-9501), as ops.EvaluationSample keeps it.</summary>
/// <param name="Series">The evaluation, subject and fact the value belongs to.</param>
/// <param name="Value">The value, as a number.</param>
/// <param name="MeasuredAt">The moment of what was judged.</param>
/// <param name="RunId">The run that reported it; none for a subject outside a run.</param>
public sealed record EvaluationSample(EvaluationSampleSeries Series, double Value, DateTimeOffset MeasuredAt, Guid? RunId);
