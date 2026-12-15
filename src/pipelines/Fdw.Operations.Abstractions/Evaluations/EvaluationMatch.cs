using System;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A rule whose criteria hold for a set of values (FDW-3936), found without firing anything; or a hold a policy keeps open on the subject (FDW-9493).</summary>
/// <param name="EvaluationName">The evaluation.</param>
/// <param name="RuleNumber">The rule, counted from 1; 0 for a hold a policy keeps open.</param>
/// <param name="PolicyId">The policy the rule refers to, or the policy that opened the hold.</param>
/// <param name="Reason">The sentence saying which rule matched and the values it read, or which hold is open and until when.</param>
public sealed record EvaluationMatch(string EvaluationName, int RuleNumber, Guid PolicyId, string Reason);
