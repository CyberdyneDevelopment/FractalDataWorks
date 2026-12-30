using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fdw.Data.Options;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions.DataConfigurationRules;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.DataConfigurationRules;

/// <summary>
/// What a rule and its values are checked against before anything is written (FDW-6345): the path through the option layer, the value count
/// the kind takes, and the owner and value kinds. Each reason is the contract's own coded message, and the option layer's path failures are
/// turned into the ones that say the same thing for a rule, so a caller sees one set.
/// </summary>
internal static class DataConfigurationRuleChecks
{
    /// <summary>Resolves the path and method of a rule to the kind they name, or says why they do not.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<IRuleKind> Kind<TOwner>(ILogger<TOwner> logger, string rule, IReadOnlyList<string>? path, string? method)
    {
        if (path is null || path.Count == 0)
            return Failure.From(DataOptionRulesLog<TOwner>.PathEmpty(logger, rule));

        var text = string.Join(DataConfigurationRuleRows.PathSeparator, path);
        for (var index = 0; index < path.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(path[index]))
                return Failure.From(DataOptionRulesLog<TOwner>.PathSegmentEmpty(logger, text, index + 1));
        }

        if (string.IsNullOrWhiteSpace(method))
            return Failure.From(DataOptionRulesLog<TOwner>.MethodMissing(logger, text));

        var resolved = RulePaths.Resolve(logger, path, method);
        if (resolved.IsCancelled) return resolved.PassUp<IRuleKind>();

        return resolved.HasSucceeded(out var resolvedValue) && resolvedValue is { } kind
            ? Result<IRuleKind>.Succeeded(kind)
            : Failure.From(Mapped(logger, resolved, path, text, method));
    }

    /// <summary>Checks the owner kind against the owner kinds collection.</summary>
    [ReturnsResultCodes(31687)]
    internal static IGenericMessage? Owner(ILogger<DataConfigurationRuleService> logger, string ownerKind)
    {
        return DataOwnerChecks.KindRefusal(logger, DataOptionOwnerKinds.ForRules(), ownerKind);
    }

    /// <summary>Checks the values of a rule: one is needed, each is stated whole, and the number is one the kind takes.</summary>
    internal static List<IGenericMessage> Values(
        ILogger<DataConfigurationRuleService> logger, string rule, string pathText, IRuleKind? kind, IReadOnlyList<NewDataConfigurationRuleValue>? values)
    {
        var messages = new List<IGenericMessage>();
        if (values is null || values.Count == 0)
        {
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ValueMissing(logger, rule));
            return messages;
        }

        for (var index = 0; index < values.Count; index++)
            messages.AddRange(One(logger, rule, index + 1, values[index]));

        if (kind is not null && (values.Count < kind.MinValues || (kind.MaxValues is { } most && values.Count > most)))
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ValueCountNotTaken(logger, rule, pathText, Takes(kind), values.Count));

        return messages;
    }

    /// <summary>Checks one value on its own: its ordinal, its kind and that its content is the one member its kind holds.</summary>
    internal static List<IGenericMessage> One(ILogger<DataConfigurationRuleService> logger, string rule, int position, NewDataConfigurationRuleValue value)
    {
        var messages = new List<IGenericMessage>();
        if (value.Ordinal is null)
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ValueOrdinalMissing(logger, rule, position));

        if (string.IsNullOrWhiteSpace(value.Kind))
        {
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ValueKindMissing(logger, rule, position));
            return messages;
        }

        var kind = DataOptionValueKinds.ByName(value.Kind);
        if (ReferenceEquals(kind, DataOptionValueKinds.NotFound))
        {
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ValueKindNotFound(logger, value.Kind, string.Join(", ", DataOptionValueKinds.All().Select(known => known.Name))));
            return messages;
        }

        if (value.Value is not null && value.Parameter is not null)
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ValueLiteralAndParameter(logger, rule, position));
        else if (string.Equals(kind.Member, "parameter", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(value.Parameter))
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ParameterNameMissing(logger, rule, position));
        else if (string.Equals(kind.Member, "value", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(value.Value))
            messages.Add(DataOptionRulesLog<DataConfigurationRuleService>.ValueMissing(logger, rule));

        return messages;
    }

    internal static string Takes(IRuleKind kind) =>
        kind.MaxValues is not { } most
            ? kind.MinValues.ToString(CultureInfo.InvariantCulture) + " or more"
            : most == kind.MinValues
                ? most.ToString(CultureInfo.InvariantCulture)
                : kind.MinValues.ToString(CultureInfo.InvariantCulture) + " to " + most.ToString(CultureInfo.InvariantCulture);

    // The option layer's failures say what happened to the path; the contract's messages say it for the rule.
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static IGenericMessage Mapped<TOwner>(ILogger<TOwner> logger, Result<IRuleKind> failed, IReadOnlyList<string> path, string text, string method)
    {
        var details = failed.Details!;
        var problem = failed.Code?.Name is { } codeName ? DataOptionPathProblems.ByName(codeName) : DataOptionPathProblems.NotFound;
        return ReferenceEquals(problem, DataOptionPathProblems.NotFound)
            ? DataOptionRulesLog<TOwner>.MethodNotFound(logger, text, method, details.GetValue<string>("KindMethod")!)
            : problem.Message(logger, details, path, text);
    }
}
