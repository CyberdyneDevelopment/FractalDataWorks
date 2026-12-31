using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Maps an evaluation between the payload of the routes and the configuration the provider stores (FDW-3948). Criteria travel in the filter form the data routes take and are
/// stored as filter group and condition rows; the data type of a condition is the type of the value the evaluation type reports for its field. Nothing is assumed: a payload
/// that does not state what a stored evaluation needs is refused, naming it, and so is stored data that is not what it should be. Since FDW-9546 the type reads and writes its
/// own members (<see cref="IEvaluationType.ReadConfiguration"/>).
/// </summary>
public static class EvaluationMapper
{
    private const string AllOperator = "All";
    private const string AnyOperator = "Any";

    /// <summary>
    /// Builds the configuration to store from a payload (FDW-9546): the type reads its own members from <c>configuration</c>, the domain row's members come from the payload,
    /// and each rule's criteria are mapped against the values the type measures and read back as the runner reads them.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <param name="id">The evaluation's identifier: new for a create, the stored one for a replace.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The configuration, of the payload's type; a refusal stating what the payload does not state or the type cannot read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IEvaluationImplementationConfiguration> ToConfiguration(EvaluationPayload payload, Guid id, ILogger logger)
    {
        if (payload.IsEnabled is not { } isEnabled)
        {
            return EvaluationRefusal.Of<IEvaluationImplementationConfiguration>(payload.Name, "it does not state isEnabled", logger);
        }

        if (payload.FiresOnEntry is not { } firesOnEntry)
        {
            return EvaluationRefusal.Of<IEvaluationImplementationConfiguration>(payload.Name, "it does not state firesOnEntry", logger);
        }

        var type = EvaluationTypes.ByName(payload.Type);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return Failure.From(
                OperationsResultCodes.ByName("EvaluationTypeUnknown"), logger, ResultDetails.Create().With("Evaluation", payload.Name).With("Type", payload.Type));
        }

        var read = type.ReadConfiguration(payload.Name, payload.Configuration, logger);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read.PassUp<IEvaluationImplementationConfiguration>();
        }

        if (readValue is not IEvaluationImplementationConfiguration configuration)
        {
            return EvaluationRefusal.Of<IEvaluationImplementationConfiguration>(payload.Name, $"the type '{type.Name}' makes a configuration that carries no rules", logger);
        }

        var rules = new List<EvaluationRuleConfiguration>();
        for (var i = 0; i < payload.Rules.Count; i++)
        {
            var rule = Rule(payload.Name, type, payload.Rules[i], i + 1, logger);
            if (!rule.HasSucceeded(out var ruleValue) || ruleValue is null)
            {
                return rule.PassUp<IEvaluationImplementationConfiguration>();
            }

            rules.Add(ruleValue);
        }

        configuration.Id = id;
        configuration.Name = payload.Name;
        configuration.Domain = EvaluationDomain.Name;
        configuration.Implementation = type.Name;
        configuration.Description = payload.Description;
        configuration.IsEnabled = isEnabled;
        configuration.FiresOnEntry = firesOnEntry;
        configuration.Rules = rules;

        // Why the rules are read back here: the runner reads them so, and criteria it cannot read are refused before they are stored, not at the first judgment.
        var judged = EvaluationDefinitions.Rules(type.Name, type.Fields, configuration, logger);
        return !judged.IsSuccess
            ? judged.PassUp<IEvaluationImplementationConfiguration>()
            : Result<IEvaluationImplementationConfiguration>.Succeeded(configuration);
    }

    /// <summary>Builds the payload that answers a read from a stored evaluation: its type writes its own members as a create states them.</summary>
    /// <param name="stored">The stored evaluation.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The payload; a refusal when its type is not registered in this host (<c>EvaluationTypeNotRegistered</c>) or a rule holds rows that do not make criteria.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<EvaluationPayload> ToPayload(IEvaluationImplementationConfiguration stored, ILogger logger)
    {
        var type = EvaluationTypes.ByName(stored.Implementation);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return Failure.From(
                OperationsResultCodes.ByName("EvaluationTypeNotRegistered"), logger, ResultDetails.Create().With("Evaluation", stored.Name).With("EvaluationType", stored.Implementation));
        }

        var written = type.WriteConfiguration(stored, logger);
        if (!written.HasSucceeded(out var writtenValue) || writtenValue is not { } own)
        {
            return written.PassUp<EvaluationPayload>();
        }

        var rules = new List<EvaluationRulePayload>();
        foreach (var rule in stored.Rules.OrderBy(rule => rule.Ordinal))
        {
            var read = RuleOf(stored.Name, rule, logger);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
            {
                return read.PassUp<EvaluationPayload>();
            }

            rules.Add(readValue);
        }

        return Result<EvaluationPayload>.Succeeded(new EvaluationPayload
        {
            Id = stored.Id,
            Name = stored.Name,
            Description = stored.Description,
            Type = stored.Implementation,
            IsEnabled = stored.IsEnabled,
            FiresOnEntry = stored.FiresOnEntry,
            Configuration = JsonSerializer.SerializeToElement(own),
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
            IsEnabled = item.IsEnabled,
            FiresOnEntry = item.FiresOnEntry,
            RuleCount = item.Rules.Count,
        };
    }

    // A stored value as the JSON scalar of its data type; text when it does not read as that type, so the stored value is shown as it is.
    private static JsonValue? ScalarNode(string dataType, string? text) => text is null ? null : EvaluationDataTypes.ByName(dataType).Scalar(text);

    /// <summary>Builds what the subject's evaluations route answers for an evaluation attached there (FDW-9546): the summary, and its last judgment on the subject when it has one.</summary>
    /// <param name="item">The attached evaluation.</param>
    /// <param name="last">The last judgments on the subject, one per evaluation.</param>
    /// <returns>The answer.</returns>
    public static SubjectEvaluationResponse ToSubjectEvaluation(IEvaluationImplementationConfiguration item, IReadOnlyList<EvaluationLastJudgment> last)
    {
        var judgment = last.FirstOrDefault(candidate => candidate.EvaluationId == item.Id);
        return new SubjectEvaluationResponse
        {
            Id = item.Id,
            Name = item.Name,
            Description = item.Description,
            Type = item.Implementation,
            IsEnabled = item.IsEnabled,
            FiresOnEntry = item.FiresOnEntry,
            RuleCount = item.Rules.Count,
            LastJudgment = judgment is null
                ? null
                : new EvaluationJudgmentResponse
                {
                    JudgedAt = judgment.JudgedAt,
                    Outcome = judgment.Outcome,
                    NotJudgedReason = judgment.NotJudgedReason,
                    LastFiredAt = judgment.LastFiredAt,
                    LastFiredPolicyId = judgment.LastFiredPolicyId,
                    LastFiredPolicyName = judgment.LastFiredPolicyName,
                },
        };
    }

    [ReturnsResultCodes(20012, 90002, 91010)]
    private static Result<EvaluationRuleConfiguration> Rule(string evaluation, IEvaluationType type, EvaluationRulePayload payload, int ordinal, ILogger logger)
    {
        if (payload.Criteria.ValueKind != JsonValueKind.Object)
        {
            return EvaluationRefusal.Of<EvaluationRuleConfiguration>(evaluation, $"rule {ordinal} does not state criteria as a filter object", logger);
        }

        var groups = new List<EvaluationFilterGroupConfiguration>();
        var root = Group(evaluation, type, payload.Criteria, null, 1, ordinal, groups, logger);
        if (!root.IsSuccess)
        {
            return root.PassUp<EvaluationRuleConfiguration>();
        }

        return Result<EvaluationRuleConfiguration>.Succeeded(new EvaluationRuleConfiguration
        {
            Id = Guid.CreateVersion7(),
            Ordinal = ordinal,
            PolicyId = payload.PolicyId,
            FilterGroups = groups,
        });
    }

    // A node that is a condition on its own is the root: it is wrapped in an All group, since the stored criteria have one root group.
    [ReturnsResultCodes(20012, 90002, 91010)]
    private static Result Group(string evaluation, IEvaluationType type, JsonElement node, Guid? parent, int place, int rule, List<EvaluationFilterGroupConfiguration> groups, ILogger logger)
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
            return EvaluationRefusal.Of<bool>(evaluation, $"rule {rule} has a group whose logic is neither And nor Or", logger).WithoutValue();
        }

        groups.Add(group);
        foreach (var item in isGroup ? children.EnumerateArray().ToList() : new List<JsonElement> { node })
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return EvaluationRefusal.Of<bool>(evaluation, $"rule {rule} has a criteria node that is not an object", logger).WithoutValue();
            }

            if (isGroup && item.TryGetProperty("nodes", out _))
            {
                var nested = Group(evaluation, type, item, group.Id, groups.Count(candidate => candidate.ParentGroupId == group.Id) + 1, rule, groups, logger);
                if (!nested.IsSuccess)
                {
                    return nested;
                }

                continue;
            }

            var condition = Condition(evaluation, type, item, group.Conditions.Count + 1, rule, logger);
            if (!condition.HasSucceeded(out var conditionValue) || conditionValue is null)
            {
                return condition.PassUp();
            }

            group.Conditions.Add(conditionValue);
        }

        return Result.Succeeded();
    }

    private static string OperatorOf(JsonElement group)
    {
        var logic = group.TryGetProperty("logic", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return string.Equals(logic, "And", StringComparison.OrdinalIgnoreCase) ? AllOperator
            : string.Equals(logic, "Or", StringComparison.OrdinalIgnoreCase) ? AnyOperator
            : string.Empty;
    }

    [ReturnsResultCodes(20012)]
    private static Result<EvaluationFilterConditionConfiguration> Condition(string evaluation, IEvaluationType type, JsonElement node, int place, int rule, ILogger logger)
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

        return Result<EvaluationFilterConditionConfiguration>.Succeeded(new EvaluationFilterConditionConfiguration
        {
            Id = Guid.CreateVersion7(),
            FieldName = reported.Name,
            Operator = comparison,
            Value = node.TryGetProperty("value", out var scalar) ? TextOf(scalar) : null,
            DataType = dataType,
            Ordinal = place,
        });
    }

    // The data type a stored condition states for a value of a .NET type: the six the reader accepts. Whole numbers are stored as Int64 and fractions as Double; any other type has none.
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

    [ReturnsResultCodes(20012)]
    private static Result<EvaluationRulePayload> RuleOf(string evaluation, EvaluationRuleConfiguration rule, ILogger logger)
    {
        var roots = rule.FilterGroups.Where(group => group.ParentGroupId is null).ToList();
        if (roots.Count != 1)
        {
            return EvaluationRefusal.Of<EvaluationRulePayload>(evaluation, $"rule {rule.Ordinal} has {roots.Count} root filter groups; criteria need exactly one", logger);
        }

        return Result<EvaluationRulePayload>.Succeeded(new EvaluationRulePayload
        {
            Criteria = JsonSerializer.SerializeToElement(GroupNode(roots[0], rule)),
            PolicyId = rule.PolicyId,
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
