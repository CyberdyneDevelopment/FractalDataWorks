using System;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>One rule of a PipelineRun evaluation a scenario attaches (FDW-9589): one condition on a field the type measures, and the policy it fires.</summary>
/// <param name="Field">The field the condition reads.</param>
/// <param name="Comparison">The operator, an option of the filter operators.</param>
/// <param name="Value">The value compared, as stored.</param>
/// <param name="DataType">The data type the value is stored as.</param>
/// <param name="PolicyId">The policy the rule fires.</param>
internal sealed record PipelineRunRule(string Field, string Comparison, string Value, string DataType, Guid PolicyId);
