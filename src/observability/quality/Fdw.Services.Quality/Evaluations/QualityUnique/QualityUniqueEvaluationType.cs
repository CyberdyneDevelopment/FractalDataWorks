using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityUnique;

/// <summary>The Unique quality evaluation type (FDW-9497): Rows whose field repeats a value another row holds break the check; a row with no value is not counted.</summary>
[Implementation(typeof(EvaluationTypes), "QualityUnique")]
public sealed class QualityUniqueEvaluationType : QualityEvaluationTypeBase<QualityUniqueEvaluator, QualityUniqueEvaluatorFactory, QualityUniqueEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityUniqueEvaluationType"/> class.</summary>
    public QualityUniqueEvaluationType()
        : base(
            "QualityUnique",
            "Field unique",
            "Rows whose field repeats a value another row holds break the check; a row with no value is not counted.",
            QualityUniqueEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityUniqueEvaluationConfiguration.FieldName), typeof(string), true, "The field the check reads.", []),
            ])
    {
    }
}
