using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Maps an evaluation between the payload of the routes and the configuration the provider stores (FDW-3948). Criteria travel in the filter form the data routes take and are
/// stored as filter group and condition rows; the data type of a condition is the type of the value the evaluation type reports for its field. Nothing is assumed: a payload
/// that does not state what a stored evaluation needs is refused, naming it, and so is stored data that is not what it should be.
/// </summary>
public static class EvaluationMapper
{
    private const string AllOperator = "All";
    private const string AnyOperator = "Any";

    /// <summary>Builds the configuration to store from a payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="id">The evaluation's identifier: new for a create, the stored one for a replace.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The configuration; a refusal naming what the payload does not state.</returns>
    public static IGenericResult<EvaluationImplementationConfiguration> ToConfiguration(EvaluationPayload payload, Guid id, ILogger logger)
    {
        if (payload.IsEnabled is not { } isEnabled)
        {
            return EvaluationRefusal.Of<EvaluationImplementationConfiguration>(payload.Name, "it does not state isEnabled", logger);
        }

        if (payload.FiresOnEntry is not { } firesOnEntry)
        {
            return EvaluationRefusal.Of<EvaluationImplementationConfiguration>(payload.Name, "it does not state firesOnEntry", logger);
        }

        var type = EvaluationTypes.ByName(payload.Type);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return EvaluationRefusal.Of<EvaluationImplementationConfiguration>(payload.Name, $"'{payload.Type}' is not an evaluation type", logger);
        }

        var rules = new List<EvaluationRuleConfiguration>();
        for (var i = 0; i < payload.Rules.Count; i++)
        {
            var rule = Rule(payload.Name, type, payload.Rules[i], i + 1, logger);
            if (rule.IsFailure || rule.Value is null)
            {
                return rule.ToNewResult<EvaluationImplementationConfiguration>();
            }

            rules.Add(rule.Value);
        }

        var parameters = new List<EvaluationParameterConfiguration>();
        foreach (var parameter in payload.Parameters)
        {
            var rows = ParameterRows(payload.Name, type, parameter, logger);
            if (rows.IsFailure || rows.Value is null)
            {
                return rows.ToNewResult<EvaluationImplementationConfiguration>();
            }

            parameters.AddRange(rows.Value);
        }

        return GenericResult<EvaluationImplementationConfiguration>.Success(new EvaluationImplementationConfiguration
        {
            Id = id,
            Name = payload.Name,
            Implementation = type.Name,
            Description = payload.Description,
            IsEnabled = isEnabled,
            FiresOnEntry = firesOnEntry,
            SubjectKind = type.SubjectKind,
            Parameters = parameters,
            Rules = rules,
        });
    }

    /// <summary>Builds the payload that answers a read from a stored evaluation.</summary>
    /// <param name="stored">The stored evaluation.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The payload; a refusal when a rule holds rows that do not make criteria.</returns>
    public static IGenericResult<EvaluationPayload> ToPayload(IEvaluationImplementationConfiguration stored, ILogger logger)
    {
        var type = EvaluationTypes.ByName(stored.Implementation);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return EvaluationRefusal.Of<EvaluationPayload>(stored.Name, $"it is stored with the type '{stored.Implementation}', which is not an evaluation type", logger);
        }

        var parameters = new List<EvaluationParameterPayload>();
        foreach (var group in stored.Parameters.GroupBy(parameter => parameter.Name, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var declared = type.Parameters.FirstOrDefault(candidate => string.Equals(candidate.Name, group.Key, StringComparison.Ordinal));
            if (declared is null)
            {
                return EvaluationRefusal.Of<EvaluationPayload>(stored.Name, $"it stores the parameter '{group.Key}', which the type '{type.Name}' does not declare", logger);
            }

            parameters.Add(ParameterPayload(declared, group));
        }

        var rules = new List<EvaluationRulePayload>();
        foreach (var rule in stored.Rules.OrderBy(rule => rule.Ordinal))
        {
            var read = RuleOf(stored.Name, rule, logger);
            if (read.IsFailure || read.Value is null)
            {
                return read.ToNewResult<EvaluationPayload>();
            }

            rules.Add(read.Value);
        }

        return GenericResult<EvaluationPayload>.Success(new EvaluationPayload
        {
            Name = stored.Name,
            Description = stored.Description,
            Type = stored.Implementation,
            IsEnabled = stored.IsEnabled,
            FiresOnEntry = stored.FiresOnEntry,
            Parameters = parameters,
            Rules = rules,
        });
    }

    /// <summary>Builds the summary a list shows from a stored evaluation.</summary>
    /// <param name="item">The stored evaluation.</param>
    /// <returns>The summary.</returns>
    public static EvaluationSummaryResponse ToSummary(IEvaluationImplementationConfiguration item)
    {
        return new EvaluationSummaryResponse
        {
            Id = item.Id,
            Name = item.Name,
            Description = item.Description,
            Type = item.Implementation,
            SubjectKind = item.SubjectKind,
            IsEnabled = item.IsEnabled,
            FiresOnEntry = item.FiresOnEntry,
            RuleCount = item.Rules.Count,
        };
    }

    private static IGenericResult<List<EvaluationParameterConfiguration>> ParameterRows(string evaluation, IEvaluation type, EvaluationParameterPayload parameter, ILogger logger)
    {
        var declared = type.Parameters.FirstOrDefault(candidate => string.Equals(candidate.Name, parameter.Name, StringComparison.Ordinal));
        if (declared is null)
        {
            return EvaluationRefusal.Of<List<EvaluationParameterConfiguration>>(evaluation, $"the type '{type.Name}' declares no parameter '{parameter.Name}'", logger);
        }

        var values = declared.IsList
            ? parameter.Value.ValueKind == JsonValueKind.Array ? parameter.Value.EnumerateArray().ToList() : null
            : parameter.Value.ValueKind == JsonValueKind.Array ? null : new List<JsonElement> { parameter.Value };
        if (values is null || values.Count == 0)
        {
            return EvaluationRefusal.Of<List<EvaluationParameterConfiguration>>(evaluation, declared.IsList
                ? $"the parameter '{declared.Name}' takes a list and states none"
                : $"the parameter '{declared.Name}' takes one value", logger);
        }

        var dataType = DataTypeOf(declared.ValueType);
        if (dataType is null)
        {
            return EvaluationRefusal.Of<EvaluationParameterConfiguration>(evaluation, $"the parameter '{declared.Name}' is a {declared.ValueType.Name}, which a stored parameter cannot hold", logger).ToNewResult<List<EvaluationParameterConfiguration>>();
        }

        var rows = new List<EvaluationParameterConfiguration>();
        foreach (var value in values)
        {
            var text = TextOf(value);
            if (text is null)
            {
                return EvaluationRefusal.Of<List<EvaluationParameterConfiguration>>(evaluation, $"the parameter '{declared.Name}' has a value that is not a text, number or true/false", logger);
            }

            rows.Add(new EvaluationParameterConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = declared.Name,
                Value = text,
                DataType = dataType,
                Ordinal = rows.Count + 1,
            });
        }

        return GenericResult<List<EvaluationParameterConfiguration>>.Success(rows);
    }

    // A parameter the type declares as a list is an array whatever its length; any other is the one value it has.
    private static EvaluationParameterPayload ParameterPayload(EvaluationParameterDeclaration declared, IGrouping<string, EvaluationParameterConfiguration> rows)
    {
        var values = rows.OrderBy(row => row.Ordinal).Select(row => ScalarNode(row.DataType, row.Value)).ToList();
        return new EvaluationParameterPayload
        {
            Name = declared.Name,
            Value = JsonSerializer.SerializeToElement<JsonNode?>(declared.IsList ? new JsonArray([.. values]) : values[0]),
        };
    }

    // A stored value as the JSON scalar of its data type; text when it does not read as that type, so the stored value is shown as it is.
    private static JsonValue? ScalarNode(string dataType, string? text) => text is null ? null : EvaluationDataTypes.ByName(dataType).Scalar(text);

    private static IGenericResult<EvaluationRuleConfiguration> Rule(string evaluation, IEvaluation type, EvaluationRulePayload payload, int ordinal, ILogger logger)
    {
        if (payload.Criteria.ValueKind != JsonValueKind.Object)
        {
            return EvaluationRefusal.Of<EvaluationRuleConfiguration>(evaluation, $"rule {ordinal} does not state criteria as a filter object", logger);
        }

        var groups = new List<EvaluationFilterGroupConfiguration>();
        var root = Group(evaluation, type, payload.Criteria, null, 1, ordinal, groups, logger);
        if (root.IsFailure)
        {
            return root.ToNewResult<EvaluationRuleConfiguration>();
        }

        return GenericResult<EvaluationRuleConfiguration>.Success(new EvaluationRuleConfiguration
        {
            Id = Guid.CreateVersion7(),
            Ordinal = ordinal,
            Escalation = payload.Escalation,
            EscalationPolicy = payload.EscalationPolicy,
            FilterGroups = groups,
            Notifications = [.. payload.NotificationRules.Select((name, index) => new EvaluationRuleNotificationConfiguration
            {
                Id = Guid.CreateVersion7(),
                NotificationRuleName = name,
                Ordinal = index + 1,
            })],
        });
    }

    // A node that is a condition on its own is the root: it is wrapped in an All group, since the stored criteria have one root group.
    private static IGenericResult Group(string evaluation, IEvaluation type, JsonElement node, Guid? parent, int place, int rule, List<EvaluationFilterGroupConfiguration> groups, ILogger logger)
    {
        var isGroup = node.TryGetProperty("nodes", out var children) && children.ValueKind == JsonValueKind.Array;
        var group = new EvaluationFilterGroupConfiguration
        {
            Id = Guid.CreateVersion7(),
            ParentGroupId = parent,
            Operator = isGroup ? OperatorOf(node) : AllOperator,
            Ordinal = place,
        };
        if (group.Operator.Length == 0)
        {
            return EvaluationRefusal.Of<bool>(evaluation, $"rule {rule} has a group whose logic is neither And nor Or", logger);
        }

        groups.Add(group);
        foreach (var item in isGroup ? children.EnumerateArray().ToList() : new List<JsonElement> { node })
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return EvaluationRefusal.Of<bool>(evaluation, $"rule {rule} has a criteria node that is not an object", logger);
            }

            if (isGroup && item.TryGetProperty("nodes", out _))
            {
                var nested = Group(evaluation, type, item, group.Id, groups.Count(candidate => candidate.ParentGroupId == group.Id) + 1, rule, groups, logger);
                if (nested.IsFailure)
                {
                    return nested;
                }

                continue;
            }

            var condition = Condition(evaluation, type, item, group.Conditions.Count + 1, rule, logger);
            if (condition.IsFailure || condition.Value is null)
            {
                return condition;
            }

            group.Conditions.Add(condition.Value);
        }

        return GenericResult.Success();
    }

    private static string OperatorOf(JsonElement group)
    {
        var logic = group.TryGetProperty("logic", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return string.Equals(logic, "And", StringComparison.OrdinalIgnoreCase) ? AllOperator
            : string.Equals(logic, "Or", StringComparison.OrdinalIgnoreCase) ? AnyOperator
            : string.Empty;
    }

    private static IGenericResult<EvaluationFilterConditionConfiguration> Condition(string evaluation, IEvaluation type, JsonElement node, int place, int rule, ILogger logger)
    {
        var field = node.TryGetProperty("field", out var fieldName) && fieldName.ValueKind == JsonValueKind.String ? fieldName.GetString() : null;
        if (string.IsNullOrWhiteSpace(field))
        {
            return EvaluationRefusal.Of<EvaluationFilterConditionConfiguration>(evaluation, $"rule {rule} has a condition that names no field", logger);
        }

        var reported = type.Fields.FirstOrDefault(candidate => string.Equals(candidate.Name, field, StringComparison.OrdinalIgnoreCase));
        if (reported is null)
        {
            return EvaluationRefusal.Of<EvaluationFilterConditionConfiguration>(evaluation, $"rule {rule} names '{field}', which the type '{type.Name}' does not report", logger);
        }

        var dataType = DataTypeOf(reported.ValueType);
        if (dataType is null)
        {
            return EvaluationRefusal.Of<EvaluationFilterConditionConfiguration>(evaluation, $"rule {rule}: the value '{reported.Name}' is a {reported.ValueType.Name}, which a stored condition cannot hold", logger);
        }

        var comparison = node.TryGetProperty("operator", out var operatorName) && operatorName.ValueKind == JsonValueKind.String ? operatorName.GetString() : null;
        if (string.IsNullOrWhiteSpace(comparison))
        {
            return EvaluationRefusal.Of<EvaluationFilterConditionConfiguration>(evaluation, $"rule {rule} has a condition on '{field}' that names no operator", logger);
        }

        if (!reported.Operators.Contains(comparison, StringComparer.Ordinal))
        {
            return EvaluationRefusal.Of<EvaluationFilterConditionConfiguration>(evaluation, $"rule {rule} compares '{field}' with '{comparison}', which a {reported.ValueType.Name} value does not take; it takes {string.Join(", ", reported.Operators)}", logger);
        }

        return GenericResult<EvaluationFilterConditionConfiguration>.Success(new EvaluationFilterConditionConfiguration
        {
            Id = Guid.CreateVersion7(),
            FieldName = reported.Name,
            Operator = comparison,
            Value = node.TryGetProperty("value", out var scalar) ? TextOf(scalar) : null,
            DataType = dataType,
            Ordinal = place,
        });
    }

    // The data type a stored condition or parameter states for a value of a .NET type: the six the reader accepts. Whole numbers are stored as Int64 and fractions as Double; any other type has none.
    private static readonly Dictionary<Type, string> DataTypes = new()
    {
        [typeof(byte)] = "Int64",
        [typeof(sbyte)] = "Int64",
        [typeof(short)] = "Int64",
        [typeof(ushort)] = "Int64",
        [typeof(int)] = "Int64",
        [typeof(uint)] = "Int64",
        [typeof(long)] = "Int64",
        [typeof(float)] = "Double",
        [typeof(double)] = "Double",
        [typeof(decimal)] = "Double",
        [typeof(bool)] = "Boolean",
        [typeof(string)] = "String",
        [typeof(TimeSpan)] = "TimeSpan",
        [typeof(DateTimeOffset)] = "DateTimeOffset",
    };

    // A scalar as the invariant text the store keeps; anything that is not a scalar has no text, and the reader refuses a condition whose value is missing.
    private static readonly Dictionary<JsonValueKind, Func<JsonElement, string?>> ScalarTexts = new()
    {
        [JsonValueKind.String] = value => value.GetString(),
        [JsonValueKind.Number] = value => value.GetRawText(),
        [JsonValueKind.True] = _ => bool.TrueString,
        [JsonValueKind.False] = _ => bool.FalseString,
    };

    // An enum is looked up by its underlying type, as Type.GetTypeCode reads it.
    private static string? DataTypeOf(Type type) =>
        DataTypes.TryGetValue(type.IsEnum ? Enum.GetUnderlyingType(type) : type, out var dataType) ? dataType : null;

    private static string? TextOf(JsonElement value) =>
        ScalarTexts.TryGetValue(value.ValueKind, out var text) ? text(value) : null;

    private static IGenericResult<EvaluationRulePayload> RuleOf(string evaluation, EvaluationRuleConfiguration rule, ILogger logger)
    {
        var roots = rule.FilterGroups.Where(group => group.ParentGroupId is null).ToList();
        if (roots.Count != 1)
        {
            return EvaluationRefusal.Of<EvaluationRulePayload>(evaluation, $"rule {rule.Ordinal} has {roots.Count} root filter groups; criteria need exactly one", logger);
        }

        return GenericResult<EvaluationRulePayload>.Success(new EvaluationRulePayload
        {
            Criteria = JsonSerializer.SerializeToElement(GroupNode(roots[0], rule)),
            Escalation = rule.Escalation,
            EscalationPolicy = rule.EscalationPolicy,
            NotificationRules = [.. rule.Notifications.OrderBy(notification => notification.Ordinal).Select(notification => notification.NotificationRuleName)],
        });
    }

    private static JsonObject GroupNode(EvaluationFilterGroupConfiguration group, EvaluationRuleConfiguration rule)
    {
        var nodes = new JsonArray();
        foreach (var condition in group.Conditions.OrderBy(condition => condition.Ordinal))
        {
            nodes.Add(ConditionNode(condition));
        }

        foreach (var child in rule.FilterGroups.Where(candidate => candidate.ParentGroupId == group.Id).OrderBy(candidate => candidate.Ordinal))
        {
            nodes.Add(GroupNode(child, rule));
        }

        return new JsonObject
        {
            ["logic"] = string.Equals(group.Operator, AnyOperator, StringComparison.Ordinal) ? "Or" : "And",
            ["nodes"] = nodes,
        };
    }

    private static JsonObject ConditionNode(EvaluationFilterConditionConfiguration condition)
    {
        var node = new JsonObject { ["field"] = condition.FieldName, ["operator"] = condition.Operator };
        if (condition.Value is not null)
        {
            node["value"] = ScalarNode(condition.DataType, condition.Value);
        }

        return node;
    }
}
