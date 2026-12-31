using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// One phrase of a data test keyword's grammar (FDW-9686): a pattern of words with a placeholder for each parameter in the line, as
/// <c>the data set {dataSet} is read</c>, the parameters it reads (one may read the data table under the step), and how the values read build the
/// typed step. Matching and reading are pure.
/// </summary>
/// <remarks>
/// A placeholder captures the shortest run of text its parameter's data type can capture after which the rest of the pattern still matches; words
/// match without regard to case. A phrase whose pattern cannot be read as declared states why in <see cref="Problems"/>, matches nothing, and fails the
/// registration check (<see cref="DataTestVocabulary.Build"/>).
/// </remarks>
public sealed class DataTestPhrase
{
    private const char Open = '{';
    private const char Close = '}';

    private readonly List<string> _literals = [];
    private readonly List<IDataTestParameter> _placeholders = [];
    private readonly List<string> _problems = [];
    private readonly Func<DataTestArguments, IDataTestStep> _build;

    /// <summary>Initializes a new instance of the <see cref="DataTestPhrase"/> class.</summary>
    /// <param name="pattern">The words, with <c>{name}</c> where a parameter's value is written.</param>
    /// <param name="parameters">The parameters it reads, each in a placeholder or, for one whose data type reads a table, under the step.</param>
    /// <param name="build">Builds the typed step from the values read.</param>
    public DataTestPhrase(string pattern, IReadOnlyList<IDataTestParameter> parameters, Func<DataTestArguments, IDataTestStep> build)
    {
        Pattern = pattern;
        Parameters = parameters;
        _build = build;
        ReadPattern();
        CheckParameters();
    }

    /// <summary>Gets the pattern, as written: what an editor shows for completion.</summary>
    public string Pattern { get; }

    /// <summary>Gets the parameters the phrase reads.</summary>
    public IReadOnlyList<IDataTestParameter> Parameters { get; }

    /// <summary>Gets why the pattern cannot be read as declared; empty when it can.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>Whether <paramref name="text"/> reads as this phrase.</summary>
    /// <param name="text">The step text after its keyword.</param>
    /// <param name="captures">The run captured for each placeholder, in pattern order, when it matches.</param>
    /// <returns><see langword="true"/> when the text matches the pattern.</returns>
    public bool TryMatch(string text, out IReadOnlyList<string> captures)
    {
        var captured = new string[_placeholders.Count];
        captures = captured;
        return _problems.Count == 0 && At(text, 0, _literals[0]) && Capture(text, _literals[0].Length, 0, captured);
    }

    /// <summary>Reads the parameters of a step text this phrase matched and builds its typed step.</summary>
    /// <param name="keyword">The keyword's name, for a refusal.</param>
    /// <param name="captures">The runs <see cref="TryMatch"/> captured.</param>
    /// <param name="text">The step text, with its data table or doc string.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The typed step, or the refusal naming the parameter and why.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IDataTestStep> Read(string keyword, IReadOnlyList<string> captures, DataTestStepText text, ILogger<DataTestPhrase> logger)
    {
        if (text.DocString is not null)
            return Failure.From(DataTestGrammarLog<DataTestPhrase>.DocStringNotTaken(logger, keyword, Pattern));
        if (text.Table is not null && !Parameters.Any(parameter => parameter.DataType.ReadsTable))
            return Failure.From(DataTestGrammarLog<DataTestPhrase>.TableNotTaken(logger, keyword, Pattern));

        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var parameter in Parameters)
        {
            var index = _placeholders.IndexOf(parameter);
            if (!(parameter.DataType.ReadsTable ? text.Table is not null : index >= 0))
            {
                if (parameter.Required)
                    return Failure.From(DataTestGrammarLog<DataTestPhrase>.ParameterMissing(logger, keyword, Pattern, parameter.Name));
                continue;
            }

            var read = parameter.DataType.ReadsTable
                ? parameter.DataType.ReadTable(parameter.Name, text.Table!, logger)
                : parameter.DataType.ReadText(parameter.Name, captures[index], logger);
            if (!read.HasSucceeded(out var readValue)) return read.PassUp<IDataTestStep>();
            values[parameter.Name] = readValue!;
        }

        DataTestGrammarLog<DataTestPhrase>.StepRead(logger, keyword, text.Text, Pattern);
        return Result<IDataTestStep>.Succeeded(_build(new DataTestArguments(values)));
    }

    private static bool At(string text, int position, string literal)
        => position + literal.Length <= text.Length
            && string.Compare(text, position, literal, 0, literal.Length, StringComparison.OrdinalIgnoreCase) == 0;

    // Why the shortest run first: a run is captured lazily, so "at least 1 rows" gives the comparison "at least" and the count "1", and a
    // longer run is tried only when the rest of the pattern does not match after the shorter one.
    private bool Capture(string text, int position, int index, string[] captured)
    {
        if (index == _placeholders.Count) return position == text.Length;
        var next = _literals[index + 1];
        for (var end = position + 1; end <= text.Length; end++)
        {
            if (!At(text, end, next) || !_placeholders[index].DataType.CanCapture(text.Substring(position, end - position))) continue;
            captured[index] = text.Substring(position, end - position);
            if (Capture(text, end + next.Length, index + 1, captured)) return true;
        }

        return false;
    }

    private void ReadPattern()
    {
        var position = 0;
        while (position <= Pattern.Length)
        {
            var open = Pattern.IndexOf(Open, position);
            var close = open < 0 ? -1 : Pattern.IndexOf(Close, open + 1);
            if (open < 0 || close < 0)
            {
                if (open >= 0) _problems.Add("a '{' is not closed");
                _literals.Add(Pattern.Substring(position));
                return;
            }

            _literals.Add(Pattern.Substring(position, open - position));
            Place(Pattern.Substring(open + 1, close - open - 1));
            position = close + 1;
        }
    }

    private void Place(string name)
    {
        var parameter = Parameters.FirstOrDefault(declared => string.Equals(declared.Name, name, StringComparison.Ordinal));
        if (parameter is null)
            _problems.Add("'{" + name + "}' is none of its parameters (" + string.Join(", ", Parameters.Select(declared => declared.Name)) + ")");
        else if (parameter.DataType.ReadsTable)
            _problems.Add("'{" + name + "}' is of data type '" + parameter.DataType.Name + "', which reads the data table, not the line");
        else if (_placeholders.Contains(parameter))
            _problems.Add("'{" + name + "}' is written twice");
        else
            _placeholders.Add(parameter);
    }

    private void CheckParameters()
    {
        foreach (var parameter in Parameters.Where(parameter => !parameter.DataType.ReadsTable && !_placeholders.Contains(parameter)))
            _problems.Add("the parameter '" + parameter.Name + "' is in no placeholder and its data type reads no data table");
        if (Parameters.Count(parameter => parameter.DataType.ReadsTable) > 1)
            _problems.Add("more than one parameter reads the data table");
    }
}
