using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityMatchesPattern;

/// <summary>The evaluator of a MatchesPattern quality evaluation (FDW-9497): Rows whose field is empty or does not match the pattern break the check.</summary>
public sealed class QualityMatchesPatternEvaluator : QualityEvaluatorBase<QualityMatchesPatternEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = QualityFacts.RowsAndViolations("Rows where the field is empty or does not match the pattern.");

    private readonly Regex _pattern;

    /// <summary>Initializes a new instance of the <see cref="QualityMatchesPatternEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityMatchesPatternEvaluator(QualityMatchesPatternEvaluationConfiguration configuration, ILogger<QualityMatchesPatternEvaluator> logger)
        : base(configuration, logger)
    {
        _pattern = new Regex(configuration.Pattern, RegexOptions.None, MatchTimeout(configuration));
    }

    /// <summary>How long one match of an evaluation's pattern may take: its own limit, or the type's when it states none.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <returns>The time one match may take.</returns>
    public static TimeSpan MatchTimeout(QualityMatchesPatternEvaluationConfiguration configuration) =>
        TimeSpan.FromMilliseconds(configuration.MatchTimeoutMs ?? QualityMatchesPatternEvaluationType.DefaultMatchTimeoutMs);

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject)
    {
        try
        {
            return OfRows(subject, subject.Rows.Count(row => QualityRowValues.TextOf(row, Configuration.FieldName) is not { Length: > 0 } text || !_pattern.IsMatch(text)));
        }
        catch (RegexMatchTimeoutException exception)
        {
            return NotJudged(subject, NotJudgedReasons.ByName("PatternTimedOut"), $"a match of the field {Configuration.FieldName} took longer than {exception.MatchTimeout}");
        }
    }
}
