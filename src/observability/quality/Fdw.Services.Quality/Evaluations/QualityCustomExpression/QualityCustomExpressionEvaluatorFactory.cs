using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Results;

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
    [ReturnsResultCodes(22010)]
    protected override IGenericMessage? Refusal(QualityCustomExpressionEvaluationConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration.Expression) ? QualityEvaluationLog<Operations.Evaluations.EvaluatorFactoryBase<QualityCustomExpressionEvaluator, QualityCustomExpressionEvaluationConfiguration>>.ExpressionNotStated(Logger, configuration.Name) : null;

    /// <inheritdoc/>
    protected override QualityCustomExpressionEvaluator Build(QualityCustomExpressionEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<QualityCustomExpressionEvaluator>());
}
