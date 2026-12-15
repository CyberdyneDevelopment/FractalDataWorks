using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityNullPercentageBelow;

/// <summary>The NullPercentageBelow quality evaluation type (FDW-9497): The share of rows whose field is missing, null or blank must be at most the highest allowed share.</summary>
[Implementation(typeof(EvaluationTypes), "QualityNullPercentageBelow")]
public sealed class QualityNullPercentageBelowEvaluationType : QualityEvaluationTypeBase<QualityNullPercentageBelowEvaluator, QualityNullPercentageBelowEvaluatorFactory, QualityNullPercentageBelowEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityNullPercentageBelowEvaluationType"/> class.</summary>
    public QualityNullPercentageBelowEvaluationType()
        : base(
            "QualityNullPercentageBelow",
            "Null share at most",
            "The share of rows whose field is missing, null or blank must be at most the highest allowed share.",
            QualityNullPercentageBelowEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityNullPercentageBelowEvaluationConfiguration.FieldName), typeof(string), true, "The field the check reads.", []),
                new EvaluationConfigurationField(nameof(QualityNullPercentageBelowEvaluationConfiguration.MaxPercentage), typeof(double), true, "The highest allowed share of null values, 0 to 100.", []),
            ])
    {
    }
}
