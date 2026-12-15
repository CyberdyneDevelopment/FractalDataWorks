using System;
using Fdw.Data.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// One rule of an evaluation (FDW-3936): a condition on the values a subject reports, and the policy that acts when it holds (FDW-9493).
/// </summary>
/// <param name="Criteria">The condition, in the filter model: conditions of field, operator and value in AND/OR groups. It reads only fields the evaluation type reports.</param>
/// <param name="PolicyId">The Id of the policy that acts when the condition holds. The policy's type can act on what the evaluation judges; a rule saved with one that cannot is refused.</param>
public sealed record EvaluationRule(IFilterNode Criteria, Guid PolicyId);
