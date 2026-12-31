using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Builds the criteria of a stored rule (FDW-3936): the filter model, read from the rule's filter group and condition rows. The criteria are judged by the filter model's own
/// predicate logic, so no comparison is written here. A rule whose rows do not make a criteria is refused naming what is wrong; nothing is assumed or repaired.
/// </summary>
public static class EvaluationCriteriaReader
{
    internal const string AllOperator = "All";

    internal const string AnyOperator = "Any";

    /// <summary>Reads the criteria of a rule.</summary>
    /// <param name="evaluation">The evaluation, for a failure message.</param>
    /// <param name="rule">The stored rule.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The filter node; a failure naming what is wrong with the rows.</returns>
    [ReturnsResultCodes(20005, 91010)]
    public static Result<IFilterNode> From(string evaluation, EvaluationRuleConfiguration rule, ILogger logger)
    {
        var roots = rule.FilterGroups.Where(group => group.ParentGroupId is null).ToList();
        if (roots.Count != 1)
        {
            return Invalid(evaluation, rule, roots.Count == 0 ? "it has no root filter group" : "it has more than one root filter group", logger);
        }

        var visited = new HashSet<Guid>();
        var criteria = Group(roots[0], rule, visited, evaluation, logger);
        if (criteria.IsFailure)
        {
            return criteria;
        }

        // Every group of the rule must be one the root reaches: a group left over hangs from no group of the rule or from a cycle of groups, and
        // rows that are stored but never read are not a criteria to judge by.
        return rule.FilterGroups.FirstOrDefault(group => !visited.Contains(group.Id)) is { } stray
            ? Invalid(evaluation, rule, MakesCycle(stray, rule) ? "its filter groups make a cycle" : "a filter group hangs from no group of the rule", logger)
            : criteria;
    }

    // Whether following a group's parent links comes back to a group it has already passed.
    private static bool MakesCycle(EvaluationFilterGroupConfiguration group, EvaluationRuleConfiguration rule)
    {
        var seen = new HashSet<Guid>();
        EvaluationFilterGroupConfiguration? at = group;
        while (at is not null && seen.Add(at.Id))
        {
            at = Parent(at, rule);
        }

        return at is not null;
    }

    private static EvaluationFilterGroupConfiguration? Parent(EvaluationFilterGroupConfiguration group, EvaluationRuleConfiguration rule)
    {
        return group.ParentGroupId is { } parentId ? rule.FilterGroups.FirstOrDefault(candidate => candidate.Id == parentId) : null;
    }

    [ReturnsResultCodes(20005, 91010)]
    private static Result<IFilterNode> Group(EvaluationFilterGroupConfiguration group, EvaluationRuleConfiguration rule, HashSet<Guid> visited, string evaluation, ILogger logger)
    {
        if (!visited.Add(group.Id))
        {
            return Invalid(evaluation, rule, "its filter groups make a cycle", logger);
        }

        var groupOperator = EvaluationGroupOperators.ByWord(group.Operator);
        if (ReferenceEquals(groupOperator, EvaluationGroupOperators.NotFound))
        {
            return Invalid(evaluation, rule, $"a filter group has the operator '{group.Operator}', which is neither {AllOperator} nor {AnyOperator}", logger);
        }

        var children = new List<IFilterNode>();
        foreach (var condition in group.Conditions.OrderBy(condition => condition.Ordinal))
        {
            var node = Condition(condition, rule, evaluation, logger);
            if (!node.HasSucceeded(out var nodeValue) || nodeValue is null)
            {
                return node;
            }

            children.Add(nodeValue);
        }

        foreach (var child in rule.FilterGroups.Where(candidate => candidate.ParentGroupId == group.Id).OrderBy(candidate => candidate.Ordinal))
        {
            var node = Group(child, rule, visited, evaluation, logger);
            if (!node.HasSucceeded(out var nodeValue) || nodeValue is null)
            {
                return node;
            }

            children.Add(nodeValue);
        }

        return children.Count == 0
            ? Invalid(evaluation, rule, "a filter group has no condition and no group in it", logger)
            : Result<IFilterNode>.Succeeded(new FilterGroup { Operator = groupOperator.Logical, Nodes = children });
    }

    [ReturnsResultCodes(20005, 91010)]
    private static Result<IFilterNode> Condition(EvaluationFilterConditionConfiguration condition, EvaluationRuleConfiguration rule, string evaluation, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(condition.FieldName))
        {
            return Invalid(evaluation, rule, "a condition names no field", logger);
        }

        var filterOperator = FilterOperators.ByName(condition.Operator);
        if (ReferenceEquals(filterOperator, FilterOperators.NotFound))
        {
            return Invalid(evaluation, rule, $"'{condition.Operator}' is not a filter operator", logger);
        }

        if (string.Equals(filterOperator.Name, "In", StringComparison.Ordinal))
        {
            return Invalid(evaluation, rule, "the operator 'In' takes a list and a stored condition holds one value; state the values as conditions in an Any group", logger);
        }

        if (!filterOperator.RequiresValue)
        {
            return Result<IFilterNode>.Succeeded(new FilterCondition { PropertyName = condition.FieldName, Operator = filterOperator });
        }

        var value = ValueOf(condition);
        return value is null
            ? Invalid(evaluation, rule, $"the condition on '{condition.FieldName}' has a value that is missing or is not a {condition.DataType}", logger)
            : Result<IFilterNode>.Succeeded(new FilterCondition { PropertyName = condition.FieldName, Operator = filterOperator, Value = value });
    }

    private static object? ValueOf(EvaluationFilterConditionConfiguration condition)
    {
        return condition.Value is { } text ? EvaluationValueText.Read(condition.DataType, text) : null;
    }

    [ReturnsResultCodes(20005, 91010)]
    private static Result<IFilterNode> Invalid(string evaluation, EvaluationRuleConfiguration rule, string reason, ILogger logger) =>
        EvaluationRuleFailures.RuleInvalid(evaluation, rule.Ordinal, reason, logger).PassUp<IFilterNode>();
}
