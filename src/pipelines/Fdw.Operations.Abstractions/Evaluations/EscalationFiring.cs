using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>What a consequence is handed when its rule matched (FDW-3936).</summary>
/// <param name="Subject">What the values are about.</param>
/// <param name="EvaluationName">The evaluation whose rule matched.</param>
/// <param name="RuleNumber">The rule, counted from 1 in the order they are stated.</param>
/// <param name="Rule">The rule that matched.</param>
/// <param name="Values">The values the subject reported.</param>
/// <param name="Reason">A sentence saying which rule matched and the values it named.</param>
public sealed record EscalationFiring(
    EvaluationSubject Subject, string EvaluationName, int RuleNumber, EvaluationRule Rule, IReadOnlyDictionary<string, object?> Values, string Reason);
