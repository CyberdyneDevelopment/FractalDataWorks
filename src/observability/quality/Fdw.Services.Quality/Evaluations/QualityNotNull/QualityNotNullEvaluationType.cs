using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityNotNull;

/// <summary>The NotNull quality evaluation type (FDW-9497): Rows whose field is missing, null or blank break the check.</summary>
[Implementation(typeof(EvaluationTypes), "QualityNotNull")]
public sealed class QualityNotNullEvaluationType : QualityEvaluationTypeBase<QualityNotNullEvaluator, QualityNotNullEvaluatorFactory, QualityNotNullEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityNotNullEvaluationType"/> class.</summary>
    public QualityNotNullEvaluationType()
        : base(
            "QualityNotNull",
            "Field not null",
            "Rows whose field is missing, null or blank break the check.",
            QualityNotNullEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityNotNullEvaluationConfiguration.FieldName), typeof(string), true, "The field the check reads.", []),
            ])
    {
    }
}
