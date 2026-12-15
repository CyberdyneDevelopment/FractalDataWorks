using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityRowCountInRange;

/// <summary>The RowCountInRange quality evaluation type (FDW-9497): The number of rows the data set holds must be within the limits.</summary>
[Implementation(typeof(EvaluationTypes), "QualityRowCountInRange")]
public sealed class QualityRowCountInRangeEvaluationType : QualityEvaluationTypeBase<QualityRowCountInRangeEvaluator, QualityRowCountInRangeEvaluatorFactory, QualityRowCountInRangeEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityRowCountInRangeEvaluationType"/> class.</summary>
    public QualityRowCountInRangeEvaluationType()
        : base(
            "QualityRowCountInRange",
            "Row count in range",
            "The number of rows the data set holds must be within the limits.",
            QualityRowCountInRangeEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityRowCountInRangeEvaluationConfiguration.MinRows), typeof(long), false, "The fewest rows allowed; at least one limit is stated.", []),
                new EvaluationConfigurationField(nameof(QualityRowCountInRangeEvaluationConfiguration.MaxRows), typeof(long), false, "The most rows allowed; at least one limit is stated.", []),
            ])
    {
    }
}
