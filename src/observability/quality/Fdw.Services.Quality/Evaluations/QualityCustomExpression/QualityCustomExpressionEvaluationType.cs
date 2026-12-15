using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Quality.Evaluations.QualityCustomExpression;

/// <summary>The CustomExpression quality evaluation type (FDW-9497): An expression each row is read against; no evaluator reads expressions yet, so every check answers not judged.</summary>
[Implementation(typeof(EvaluationTypes), "QualityCustomExpression")]
public sealed class QualityCustomExpressionEvaluationType : QualityEvaluationTypeBase<QualityCustomExpressionEvaluator, QualityCustomExpressionEvaluatorFactory, QualityCustomExpressionEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityCustomExpressionEvaluationType"/> class.</summary>
    public QualityCustomExpressionEvaluationType()
        : base(
            "QualityCustomExpression",
            "Custom expression",
            "An expression each row is read against; no evaluator reads expressions yet, so every check answers not judged.",
            QualityCustomExpressionEvaluator.Fields,
            [
                new EvaluationConfigurationField(nameof(QualityCustomExpressionEvaluationConfiguration.Expression), typeof(string), true, "The expression each row is read against.", []),
            ])
    {
    }
}
