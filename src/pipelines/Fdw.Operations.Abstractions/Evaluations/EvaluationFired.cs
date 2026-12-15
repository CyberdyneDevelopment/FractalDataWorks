using System;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A rule that matched and what its policy came to (FDW-3936, FDW-9493).</summary>
/// <param name="EvaluationName">The evaluation.</param>
/// <param name="RuleNumber">The rule, counted from 1.</param>
/// <param name="PolicyId">The policy the rule refers to.</param>
/// <param name="PolicyName">The policy's name; empty when the policy could not be read.</param>
/// <param name="PolicyType">The policy's type; empty when the policy could not be read.</param>
/// <param name="Reason">The sentence saying which rule matched and the values it read.</param>
/// <param name="Result">Success when the policy acted; the failure when it could not.</param>
public sealed record EvaluationFired(string EvaluationName, int RuleNumber, Guid PolicyId, string PolicyName, string PolicyType, string Reason, IGenericResult Result);
