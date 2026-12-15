using System;
using System.Text.RegularExpressions;
using Fdw.Messages;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityMatchesPattern;

/// <summary>The factory of the MatchesPattern quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityMatchesPatternEvaluatorFactory : QualityEvaluatorFactoryBase<QualityMatchesPatternEvaluator, QualityMatchesPatternEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityMatchesPatternEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityMatchesPatternEvaluatorFactory(ILogger<QualityMatchesPatternEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override IGenericMessage? Refusal(QualityMatchesPatternEvaluationConfiguration configuration)
    {
        if (FieldRefusal(configuration, configuration.FieldName) is { } field)
        {
            return field;
        }

        if (string.IsNullOrWhiteSpace(configuration.Pattern))
        {
            return QualityEvaluationLog.PatternNotStated(Logger, configuration.Name);
        }

        if (configuration.MatchTimeoutMs is <= 0)
        {
            return QualityEvaluationLog.MatchTimeoutNotPositive(Logger, configuration.Name, configuration.MatchTimeoutMs.Value);
        }

        try
        {
            _ = new Regex(configuration.Pattern, RegexOptions.None, QualityMatchesPatternEvaluator.MatchTimeout(configuration));
            return null;
        }
        catch (ArgumentException exception)
        {
            return QualityEvaluationLog.PatternInvalid(Logger, configuration.Name, exception.Message);
        }
    }

    /// <inheritdoc/>
    protected override QualityMatchesPatternEvaluator Build(QualityMatchesPatternEvaluationConfiguration configuration) => new(configuration, Logger);
}
