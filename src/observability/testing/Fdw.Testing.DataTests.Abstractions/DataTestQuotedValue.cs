using System.Linq;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Reads a value written in double quotes, as <c>"Orders"</c>: the form of every name and text value in a data test step. A data type of a host
/// reads its quoted values here too, so every quoted value is captured and refused the same way.
/// </summary>
public static class DataTestQuotedValue
{
    private const char Quote = '"';

    /// <summary>
    /// Whether <paramref name="candidate"/> can be a quoted value: a run in double quotes with none inside, or one word with no quote, which reading
    /// then refuses by the parameter's name.
    /// </summary>
    /// <param name="candidate">The run of step text.</param>
    /// <returns><see langword="true"/> when the run can be captured.</returns>
    public static bool CanCapture(string candidate)
        => IsQuoted(candidate) || (candidate.Length > 0 && !candidate.Any(c => char.IsWhiteSpace(c) || c == Quote));

    /// <summary>Reads a quoted value.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="parameter">The parameter's name, for the refusal.</param>
    /// <param name="text">The captured run.</param>
    /// <param name="mayBeEmpty">Whether <c>""</c> is a value; a name is never empty.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The text inside the quotes, or the refusal naming the parameter.</returns>
    [ReturnsResultCodeRange(21005, 21006)]
    public static Result<object> Read<TOwner>(string parameter, string text, bool mayBeEmpty, ILogger<TOwner> logger)
    {
        if (!IsQuoted(text))
            return Failure.From(DataTestGrammarLog<TOwner>.NotQuoted(logger, parameter, text));
        if (text.Length == 2 && !mayBeEmpty)
            return Failure.From(DataTestGrammarLog<TOwner>.NameEmpty(logger, parameter));
        return Result<object>.Succeeded(text.Substring(1, text.Length - 2));
    }

    private static bool IsQuoted(string candidate)
        => candidate.Length >= 2 && candidate[0] == Quote && candidate[candidate.Length - 1] == Quote
            && candidate.IndexOf(Quote, 1) == candidate.Length - 1;
}
