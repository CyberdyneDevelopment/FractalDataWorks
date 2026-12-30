using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityInRange;

/// <summary>The InRange quality evaluation type (FDW-9497): Rows whose field is not a number, or is below the lowest or above the highest allowed value, break the check.</summary>
[Implementation(typeof(EvaluationTypes), "QualityInRange")]
public sealed class QualityInRangeEvaluationType : QualityEvaluationTypeBase<QualityInRangeEvaluator, QualityInRangeEvaluatorFactory, QualityInRangeEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityInRangeEvaluationType"/> class.</summary>
    public QualityInRangeEvaluationType()
        : base(
            "QualityInRange",
            "Field in range",
            "Rows whose field is not a number, or is below the lowest or above the highest allowed value, break the check.",
            QualityInRangeEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityInRangeEvaluationConfiguration.FieldName), typeof(string), true, "The field the check reads.", []),
                new EvaluationConfigurationField(nameof(QualityInRangeEvaluationConfiguration.MinValue), typeof(string), false, "The lowest allowed value, a number; at least one limit is stated.", []),
                new EvaluationConfigurationField(nameof(QualityInRangeEvaluationConfiguration.MaxValue), typeof(string), false, "The highest allowed value, a number; at least one limit is stated.", []),
            ])
    {
    }
}
