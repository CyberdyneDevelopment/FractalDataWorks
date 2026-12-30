using Fdw.Collections;
using Fdw.Conventions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityMatchesPattern;

/// <summary>The MatchesPattern quality evaluation type (FDW-9497): Rows whose field is empty or does not match the pattern break the check.</summary>
[Implementation(typeof(EvaluationTypes), "QualityMatchesPattern")]
public sealed class QualityMatchesPatternEvaluationType : QualityEvaluationTypeBase<QualityMatchesPatternEvaluator, QualityMatchesPatternEvaluatorFactory, QualityMatchesPatternEvaluationConfiguration>
{
    /// <summary>How long one match may take, in milliseconds, when the evaluation states no limit of its own.</summary>
    [PlatformDefault]
    public const int DefaultMatchTimeoutMs = 1000;

    /// <summary>Initializes a new instance of the <see cref="QualityMatchesPatternEvaluationType"/> class.</summary>
    public QualityMatchesPatternEvaluationType()
        : base(
            "QualityMatchesPattern",
            "Field matches pattern",
            "Rows whose field is empty or does not match the pattern break the check.",
            QualityMatchesPatternEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityMatchesPatternEvaluationConfiguration.FieldName), typeof(string), true, "The field the check reads.", []),
                new EvaluationConfigurationField(nameof(QualityMatchesPatternEvaluationConfiguration.Pattern), typeof(string), true, "The regular expression the field must match.", []),
                new EvaluationConfigurationField(nameof(QualityMatchesPatternEvaluationConfiguration.MatchTimeoutMs), typeof(int), false, "How long one match may take, in milliseconds; when not stated, the type's own limit.", []),
            ])
    {
    }
}
