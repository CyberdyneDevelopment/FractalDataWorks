using Fdw.Messages;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityCustomExpression;

/// <summary>The factory of the CustomExpression quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityCustomExpressionEvaluatorFactory : QualityEvaluatorFactoryBase<QualityCustomExpressionEvaluator, QualityCustomExpressionEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityCustomExpressionEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityCustomExpressionEvaluatorFactory(ILogger<QualityCustomExpressionEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override IGenericMessage? Refusal(QualityCustomExpressionEvaluationConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration.Expression) ? QualityEvaluationLog.ExpressionNotStated(Logger, configuration.Name) : null;

    /// <inheritdoc/>
    protected override QualityCustomExpressionEvaluator Build(QualityCustomExpressionEvaluationConfiguration configuration) => new(configuration, Logger);
}
