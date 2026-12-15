using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>What a policy is handed when the rule that refers to it fires (FDW-9493).</summary>
/// <typeparam name="TSubject">The subject the values are about.</typeparam>
/// <param name="Subject">What the values are about.</param>
/// <param name="EvaluationName">The evaluation whose rule fired.</param>
/// <param name="RuleNumber">The rule, counted from 1 in the order they are stated.</param>
/// <param name="Values">The values the subject reported.</param>
/// <param name="Reason">A sentence saying which rule matched and the values it read.</param>
public sealed record PolicyFiring<TSubject>(TSubject Subject, string EvaluationName, int RuleNumber, IReadOnlyDictionary<string, object?> Values, string Reason)
    where TSubject : IEvaluationSubject;
