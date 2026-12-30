using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// Finds and resolves the <c>{{name}}</c> run parameter references inside an expression (FDW-1109).
/// </summary>
/// <remarks>
/// <para>
/// A reference is replaced by the invariant text of the parameter's typed value. A reference with no value for the run is
/// refused, never replaced by an empty text or a default: <c>{{LastSuccessfulRun}}</c> gets its own refusal because it is
/// the case a first run hits.
/// </para>
/// <para>
/// A moment is written with its offset. <c>{{LastSuccessfulRun in America/Chicago}}</c> writes it as the date and time in that time zone, with no
/// offset, for a column that keeps none (FDW-10370): a comparison of a date that has an offset with one that has none is refused, and nothing
/// assumes the zone of a column. The zone is any identifier the host knows, <c>UTC</c> included.
/// </para>
/// <para>
/// Why a string value is checked: the expression languages that carry references split an expression on their own
/// operators and quotes, so a text value holding one could change what the expression means. A text value is therefore
/// placed only when it holds letters, digits and the few separators <see cref="IsPlaceable"/> lists, and holds no logical
/// word; anything else is refused with the reason.
/// </para>
/// </remarks>
public static class PipelineRunParameterReferences
{
    private static readonly Regex Reference = new(
        @"\{\{\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)(\s+(?i:in)\s+(?<zone>[A-Za-z0-9_+/.\- ]+?))?\s*\}\}",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));

    private static readonly string[] LogicalWords = [" and ", " or ", " not "];

    /// <summary>Lists the parameter names an expression references, each once, in order of first appearance.</summary>
    /// <param name="expression">The expression text, or <see langword="null"/>.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> Names(string? expression)
    {
        if (string.IsNullOrEmpty(expression))
            return [];
        return Reference.Matches(expression)
            .Select(match => match.Groups["name"].Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Replaces every reference in an expression by the text of its value.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">What the expression belongs to, for the refusal message.</param>
    /// <param name="expression">The expression text.</param>
    /// <param name="values">The run's typed parameter values, including the watermark when there is one.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>The expression with its references replaced, or a failure naming the reference.</returns>
    [ReturnsResultCodeRange(20205, 20207)]
    public static Result<string> Resolve<TOwner>(
        string owner,
        string expression,
        IReadOnlyDictionary<string, object?> values,
        ILogger<TOwner> logger) => Replace(owner, expression, values, logger, leaveOthers: false);

    /// <summary>Replaces only the references to the parameters in <paramref name="values"/> and leaves every other reference as written (FDW-3379).</summary>
    /// <remarks>
    /// A template is filled with the values its creator gives; a reference to a parameter nobody gave stays in the text, because it is a run parameter and a run
    /// resolves it. A value is placed by the same rule a run's value is, so what a template fill refuses is what a run would refuse.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">What the expression belongs to, for the refusal message.</param>
    /// <param name="expression">The expression text.</param>
    /// <param name="values">The typed values of the parameters to fill in.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>The expression with the given parameters' references replaced, or a failure naming the reference.</returns>
    [ReturnsResultCodeRange(20205, 20207)]
    public static Result<string> ResolveGiven<TOwner>(
        string owner,
        string expression,
        IReadOnlyDictionary<string, object?> values,
        ILogger<TOwner> logger) => Replace(owner, expression, values, logger, leaveOthers: true);

    [ReturnsResultCodeRange(20205, 20207)]
    private static Result<string> Replace<TOwner>(
        string owner,
        string expression,
        IReadOnlyDictionary<string, object?> values,
        ILogger<TOwner> logger,
        bool leaveOthers)
    {
        var builder = new StringBuilder(expression.Length);
        var last = 0;
        foreach (Match match in Reference.Matches(expression))
        {
            if (leaveOthers && !values.ContainsKey(match.Groups["name"].Value))
                continue;

            var text = TextOf(owner, match.Groups["name"].Value, match.Groups["zone"] is { Success: true } zone ? zone.Value : null, values, logger);
            if (!text.HasSucceeded(out var textValue))
                return text;
            builder.Append(expression, last, match.Index - last).Append(textValue);
            last = match.Index + match.Length;
        }

        return Result<string>.Succeeded(builder.Append(expression, last, expression.Length - last).ToString());
    }

    [ReturnsResultCodeRange(20205, 20207)]
    private static Result<string> TextOf<TOwner>(string owner, string name, string? zone, IReadOnlyDictionary<string, object?> values, ILogger<TOwner> logger)
    {
        if (!values.TryGetValue(name, out var value) || value is null)
        {
            return Failure.From(string.Equals(name, PipelineRunParameterValues.LastSuccessfulRun, StringComparison.OrdinalIgnoreCase)
                ? PipelineRunLog<TOwner>.LastSuccessfulRunMissing(logger, owner)
                : PipelineRunLog<TOwner>.RunParameterReferenceUnresolved(logger, owner, name));
        }

        if (zone is not null)
            return InZone(owner, name, zone, value, logger);

        var type = DataTypes.All().FirstOrDefault(candidate => candidate.RendersInExpressions && candidate.ClrType == value.GetType());
        if (type is null)
            return Failure.From(PipelineRunLog<TOwner>.RunParameterValueUnusable(
                logger, owner, name, "its type is not one a run parameter can have"));

        var text = type.Format(value);
        return value is string && !IsPlaceable(text)
            ? Failure.From(PipelineRunLog<TOwner>.RunParameterValueUnusable(
                logger, owner, name, "a text value holds only letters, digits, spaces and _ - . : / @ + , and no 'and', 'or' or 'not' word"))
            : Result<string>.Succeeded(text);
    }

    // The moment as the date and time in the zone, in the form a DateTime value has, without an offset.
    [ReturnsResultCodes(20207)]
    private static Result<string> InZone<TOwner>(string owner, string name, string zone, object value, ILogger<TOwner> logger)
    {
        if (value is not DateTimeOffset moment)
            return Failure.From(PipelineRunLog<TOwner>.RunParameterValueUnusable(
                logger, owner, name, "only a DateTimeOffset value can be written in a time zone"));

        return TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found)
            ? Result<string>.Succeeded(DataTypes.DateTime.Format(TimeZoneInfo.ConvertTime(moment, found).DateTime))
            : Failure.From(PipelineRunLog<TOwner>.RunParameterValueUnusable(logger, owner, name, $"'{zone}' is not a time zone this host knows"));
    }

    private static bool IsPlaceable(string text)
    {
        foreach (var character in text)
        {
            if (!char.IsLetterOrDigit(character) && " _-.:/@+,".IndexOf(character, StringComparison.Ordinal) < 0)
                return false;
        }

        var padded = " " + text + " ";
        return !LogicalWords.Any(word => padded.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
