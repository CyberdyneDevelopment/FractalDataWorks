using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Turns a stored evaluation into the definition the evaluator judges (FDW-3936), refusing one that cannot be judged: a type that is not an evaluation type, a rule that names
/// a value the type does not report, a consequence that does not exist, an Alert without a policy, a Notify without notification rules, or criteria text that does not parse.
/// Nothing is assumed or repaired.
/// </summary>
public static class EvaluationDefinitions
{
    /// <summary>Reads a stored evaluation.</summary>
    /// <param name="stored">The evaluation as the configuration provider returned it.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The definition; a failure naming the first thing wrong with it.</returns>
    public static IGenericResult<IEvaluationDefinition> From(IEvaluationImplementationConfiguration stored, ILogger logger)
    {
        var type = EvaluationTypes.ByName(stored.Implementation);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return EvaluationRuleFailures.TypeUnknown(stored.Name, stored.Implementation, logger).ToNewResult<IEvaluationDefinition>();
        }

        if (!string.Equals(type.SubjectKind, stored.SubjectKind, StringComparison.Ordinal))
        {
            return EvaluationRuleFailures.KindMismatch(stored.Name, stored.SubjectKind, type.SubjectKind, logger).ToNewResult<IEvaluationDefinition>();
        }

        var parameters = EvaluationParameterReader.From(type, stored.Name, stored.Parameters, logger);
        if (parameters.IsFailure || parameters.Value is null)
        {
            return parameters.ToNewResult<IEvaluationDefinition>();
        }

        var rules = new List<EvaluationRule>();
        foreach (var rule in stored.Rules.OrderBy(rule => rule.Ordinal))
        {
            var read = Rule(type, stored.Name, rule, logger);
            if (read.IsFailure || read.Value is null)
            {
                return read.ToNewResult<IEvaluationDefinition>();
            }

            rules.Add(read.Value);
        }

        return GenericResult<IEvaluationDefinition>.Success(new Evaluation<IEvaluation>(type, stored.Name, stored.IsEnabled, stored.FiresOnEntry, parameters.Value, rules));
    }

    /// <summary>
    /// Sees a definition as an evaluation of one kind of subject whose rules all fire one escalation action (FDW-7464), after checking both. The definition is the one the evaluator holds; this adds its
    /// subject and its action as types, so a caller that needs "a pipeline's StopRun evaluation" is given only that.
    /// </summary>
    /// <typeparam name="TSubject">The kind of subject.</typeparam>
    /// <typeparam name="TPolicy">The escalation action every rule fires.</typeparam>
    /// <param name="definition">The definition to see.</param>
    /// <param name="subject">The kind of subject, an option of <c>EvaluationSubjectKinds</c>.</param>
    /// <param name="policy">The escalation action, an option of <c>ResultPolicies</c>.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The typed evaluation, or a failure naming the evaluation: the kind it judges is not the kind asked for (<c>EvaluationSubjectKindMismatch</c>), or a rule fires another action (<c>EvaluationRuleInvalid</c>, naming the rule).</returns>
    public static IGenericResult<Evaluation<TSubject, TPolicy>> As<TSubject, TPolicy>(IEvaluationDefinition definition, TSubject subject, TPolicy policy, ILogger logger)
        where TSubject : IEvaluationSubjectKind
        where TPolicy : IResultPolicy
    {
        if (!string.Equals(definition.Type.SubjectKind, subject.Name, StringComparison.Ordinal))
        {
            return EvaluationRuleFailures.KindMismatch(definition.Name, definition.Type.SubjectKind, subject.Name, logger).ToNewResult<Evaluation<TSubject, TPolicy>>();
        }

        for (var ordinal = 0; ordinal < definition.Rules.Count; ordinal++)
        {
            if (!string.Equals(definition.Rules[ordinal].Escalation, policy.Name, StringComparison.Ordinal))
            {
                return EvaluationRuleFailures.RuleInvalid(
                    definition.Name, ordinal + 1, $"it fires '{definition.Rules[ordinal].Escalation}', and this evaluation is typed to fire only '{policy.Name}'", logger).ToNewResult<Evaluation<TSubject, TPolicy>>();
            }
        }

        return GenericResult<Evaluation<TSubject, TPolicy>>.Success(new Evaluation<TSubject, TPolicy>(definition, subject, policy));
    }

    private static IGenericResult<EvaluationRule> Rule(IEvaluation type, string evaluation, EvaluationRuleConfiguration stored, ILogger logger)
    {
        var criteria = EvaluationCriteriaReader.From(evaluation, stored, logger);
        if (criteria.IsFailure || criteria.Value is null)
        {
            return criteria.ToNewResult<EvaluationRule>();
        }

        var known = type.Fields.Select(field => field.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (EvaluationCriteria.FieldsNamed(criteria.Value).FirstOrDefault(name => !known.Contains(name)) is { } unknown)
        {
            return Invalid(evaluation, stored.Ordinal, $"it names '{unknown}', which the type '{type.Name}' does not report", logger);
        }

        if (Unaccepted(type, criteria.Value) is { } refused)
        {
            return Invalid(evaluation, stored.Ordinal, refused, logger);
        }

        var escalation = ResultPolicies.ByName(stored.Escalation);
        if (ReferenceEquals(escalation, ResultPolicies.NotFound))
        {
            return Invalid(evaluation, stored.Ordinal, $"'{stored.Escalation}' is not an escalation type", logger);
        }

        var notifications = stored.Notifications.OrderBy(notification => notification.Ordinal).Select(notification => notification.NotificationRuleName).ToList();

        if (escalation.NeedsPolicy && string.IsNullOrWhiteSpace(stored.EscalationPolicy))
        {
            return Invalid(evaluation, stored.Ordinal, $"the escalation '{escalation.Name}' needs an escalation policy and none is named", logger);
        }

        return escalation.NeedsNotificationRules && notifications.Count == 0
            ? Invalid(evaluation, stored.Ordinal, $"the escalation '{escalation.Name}' needs notification rules and none is named", logger)
            : GenericResult<EvaluationRule>.Success(new EvaluationRule(criteria.Value, escalation.Name, stored.EscalationPolicy, notifications));
    }

    // A condition whose operator its field does not accept is refused, naming both. The fields themselves were checked just before.
    private static string? Unaccepted(IEvaluation type, IFilterNode criteria)
    {
        foreach (var condition in EvaluationCriteria.ConditionsOf(criteria))
        {
            var field = type.Fields.First(candidate => string.Equals(candidate.Name, condition.PropertyName, StringComparison.OrdinalIgnoreCase));
            if (!field.Operators.Contains(condition.Operator.Name, StringComparer.Ordinal))
            {
                return $"the field '{field.Name}' does not accept the comparison '{condition.Operator.Name}'; it accepts {string.Join(", ", field.Operators)}";
            }
        }

        return null;
    }

    private static IGenericResult<EvaluationRule> Invalid(string evaluation, int rule, string reason, ILogger logger) =>
        EvaluationRuleFailures.RuleInvalid(evaluation, rule, reason, logger).ToNewResult<EvaluationRule>();
}
