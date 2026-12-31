using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// The token <c>$(Name)</c> in the text of a SQL script (FDW-1970): replaced by the value of the parameter or variable <c>Name</c> before the script
/// runs, for the names a SQL parameter cannot carry (a schema, a table, a column). Values stay <c>@parameters</c>, bound by the connection.
/// </summary>
/// <remarks>
/// Why a value must be a name: it is put into SQL text, so anything but letters, digits, underscore and dot would let a caller write SQL. A value
/// that is not a name fails the script and is not echoed; there is no escaping and no fallback. A list is the one value that is not a name: it is
/// written as <c>"A","B","C"</c> (<see cref="VariableListText"/>), and an item that holds a double quote fails the script in the same way.
/// </remarks>
public static partial class ScriptTokens
{
    // The identifier a token is replaced by when the script is read before it runs: letters, digits and underscores, so every SQL dialect reads it as a name.
    private const string MarkerPrefix = "__fdw_run_time_name_";
    private const string MarkerSuffix = "__";

    [GeneratedRegex(@"\$\(\s*(?<name>[^()\s]+)\s*\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Token();

    [GeneratedRegex(@"^[A-Za-z0-9_.]+$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ASqlName();

    /// <summary>Whether the text holds a token.</summary>
    /// <param name="text">The script text.</param>
    /// <returns><see langword="true"/> when it holds at least one <c>$(Name)</c>.</returns>
    public static bool Holds(string? text) => !string.IsNullOrEmpty(text) && Token().IsMatch(text);

    /// <summary>Lists the names the tokens of a text refer to.</summary>
    /// <param name="text">The script text.</param>
    /// <returns>The names, in the order they appear; a name used twice is listed twice.</returns>
    public static IReadOnlyList<string> Names(string text)
    {
        return [.. Token().Matches(text).Select(match => match.Groups["name"].Value)];
    }

    /// <summary>
    /// Replaces every token with an identifier that stands for the name it is given at run time (FDW-5457), so a parser can read the script before it
    /// runs and know which of its names are not known yet.
    /// </summary>
    /// <param name="text">The script text.</param>
    /// <returns>The text with each token replaced, and the identifiers that replaced them.</returns>
    public static ScriptTokenMarks Mark(string text)
    {
        var markers = new List<string>();
        var marked = Token().Replace(text, _ =>
        {
            var marker = string.Concat(MarkerPrefix, markers.Count.ToString(CultureInfo.InvariantCulture), MarkerSuffix);
            markers.Add(marker);
            return marker;
        });
        return new ScriptTokenMarks(marked, markers);
    }

    /// <summary>Replaces every token with the value of the parameter or variable it names.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">The step or component the script belongs to, for the failure.</param>
    /// <param name="text">The script text.</param>
    /// <param name="values">The parameters and variables as they are now, by name.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The text to run, or the failure that names the owner and the name that has no value or whose value is not a name.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<string> Render<TOwner>(string owner, string text, IReadOnlyDictionary<string, object?> values, ILogger<TOwner> logger)
    {
        IGenericMessage? refused = null;
        var rendered = Token().Replace(text, match =>
        {
            if (refused is not null)
            {
                return match.Value;
            }

            var name = match.Groups["name"].Value;
            var found = values.FirstOrDefault(pair => string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase));
            if (found.Key is null || found.Value is null)
            {
                refused = FlowLog<TOwner>.ScriptTokenNotGiven(logger, owner, name);
                return match.Value;
            }

            // A list is written quoted and comma-separated (FDW-5347), for a clause such as IN ($(Names)); its items are held to the same rule everywhere.
            if (VariableListText.IsList(found.Value))
            {
                if (VariableListText.TryRender((IEnumerable)found.Value, out var list))
                {
                    return list;
                }

                refused = FlowDataOptionsLog<TOwner>.ListNotWritable(logger, owner, "script", name);
                return match.Value;
            }

            var value = Convert.ToString(found.Value, CultureInfo.InvariantCulture);
            if (value is null || !ASqlName().IsMatch(value))
            {
                refused = FlowLog<TOwner>.ScriptTokenNotAName(logger, owner, name);
                return match.Value;
            }

            return value;
        });
        return refused is null ? Result<string>.Succeeded(rendered) : Failure.From(refused);
    }
}
