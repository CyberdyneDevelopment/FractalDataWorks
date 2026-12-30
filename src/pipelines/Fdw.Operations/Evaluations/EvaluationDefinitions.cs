using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Reads the rules of a stored evaluation for the runner that judges it (FDW-3936, FDW-9499), refusing one that cannot be judged: a rule that reads a value the type does
/// not report, a rule that refers to no policy, or criteria text that does not parse. Whether the policy exists and can act on the subject is checked
/// when the rule is saved (the rule validator) and again when it fires (<c>IPolicies.Act</c>; FDW-9493). Nothing is assumed or repaired.
/// </summary>
public static class EvaluationDefinitions
{
    /// <summary>
    /// Reads the rules of a stored evaluation against the fields its type measures (FDW-9499): each in the order of its Ordinal, refusing one that reads a field the type does
    /// not measure, compares it in a way its kind does not accept, refers to no policy, or whose criteria do not parse.
    /// </summary>
    /// <param name="typeName">The evaluation type's name, for the refusal.</param>
    /// <param name="fields">The fields the type measures.</param>
    /// <param name="stored">The evaluation as the configuration provider returned it.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The rules in the order they are judged; a failure naming the first rule that cannot be judged.</returns>
    [ReturnsResultCodes(20005, 91010)]
    public static Result<IReadOnlyList<EvaluationRule>> Rules(
        string typeName, IReadOnlyList<EvaluationField> fields, IEvaluationImplementationConfiguration stored, ILogger logger)
    {
        var rules = new List<EvaluationRule>();
        foreach (var rule in stored.Rules.OrderBy(rule => rule.Ordinal))
        {
            var read = Rule(typeName, fields, stored.Name, rule, logger);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
            {
                return read.PassUp<IReadOnlyList<EvaluationRule>>();
            }

            rules.Add(readValue);
        }

        return Result<IReadOnlyList<EvaluationRule>>.Succeeded(rules);
    }

    [ReturnsResultCodes(20005, 91010)]
    private static Result<EvaluationRule> Rule(string typeName, IReadOnlyList<EvaluationField> fields, string evaluation, EvaluationRuleConfiguration stored, ILogger logger)
    {
        var criteria = EvaluationCriteriaReader.From(evaluation, stored, logger);
        if (!criteria.HasSucceeded(out var criteriaValue) || criteriaValue is null)
        {
            return criteria.PassUp<EvaluationRule>();
        }

        var known = fields.Select(field => field.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (EvaluationCriteria.FieldsNamed(criteriaValue).FirstOrDefault(name => !known.Contains(name)) is { } unknown)
        {
            return Invalid(evaluation, stored.Ordinal, $"it reads '{unknown}', which the type '{typeName}' does not report", logger);
        }

        if (Unaccepted(fields, criteriaValue) is { } refused)
        {
            return Invalid(evaluation, stored.Ordinal, refused, logger);
        }

        return stored.PolicyId == Guid.Empty
            ? Invalid(evaluation, stored.Ordinal, "it refers to no policy", logger)
            : Result<EvaluationRule>.Succeeded(new EvaluationRule(criteriaValue, stored.PolicyId));
    }

    // A condition whose operator its field does not accept is refused, naming both. The fields themselves were checked just before.
    private static string? Unaccepted(IReadOnlyList<EvaluationField> fields, IFilterNode criteria)
    {
        foreach (var condition in EvaluationCriteria.ConditionsOf(criteria))
        {
            var field = fields.First(candidate => string.Equals(candidate.Name, condition.PropertyName, StringComparison.OrdinalIgnoreCase));
            if (!field.Operators.Contains(condition.Operator.Name, StringComparer.Ordinal))
            {
                return $"the field '{field.Name}' does not accept the comparison '{condition.Operator.Name}'; it accepts {string.Join(", ", field.Operators)}";
            }
        }

        return null;
    }

    [ReturnsResultCodes(20005, 91010)]
    private static Result<EvaluationRule> Invalid(string evaluation, int rule, string reason, ILogger logger) =>
        EvaluationRuleFailures.RuleInvalid(evaluation, rule, reason, logger).PassUp<EvaluationRule>();
}
