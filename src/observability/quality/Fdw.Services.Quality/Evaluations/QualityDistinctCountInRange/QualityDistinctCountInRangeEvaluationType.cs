using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityDistinctCountInRange;

/// <summary>The DistinctCountInRange quality evaluation type (FDW-9497): The number of distinct values the field holds must be within the limits.</summary>
[Implementation(typeof(EvaluationTypes), "QualityDistinctCountInRange")]
public sealed class QualityDistinctCountInRangeEvaluationType : QualityEvaluationTypeBase<QualityDistinctCountInRangeEvaluator, QualityDistinctCountInRangeEvaluatorFactory, QualityDistinctCountInRangeEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityDistinctCountInRangeEvaluationType"/> class.</summary>
    public QualityDistinctCountInRangeEvaluationType()
        : base(
            "QualityDistinctCountInRange",
            "Distinct values in range",
            "The number of distinct values the field holds must be within the limits.",
            QualityDistinctCountInRangeEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityDistinctCountInRangeEvaluationConfiguration.FieldName), typeof(string), true, "The field the check reads.", []),
                new EvaluationConfigurationField(nameof(QualityDistinctCountInRangeEvaluationConfiguration.MinCount), typeof(long), false, "The fewest distinct values allowed; at least one limit is stated.", []),
                new EvaluationConfigurationField(nameof(QualityDistinctCountInRangeEvaluationConfiguration.MaxCount), typeof(long), false, "The most distinct values allowed; at least one limit is stated.", []),
            ])
    {
    }
}
