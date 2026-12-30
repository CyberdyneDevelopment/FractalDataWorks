using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations.QualityUnique;

/// <summary>The factory of the Unique quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityUniqueEvaluatorFactory : QualityEvaluatorFactoryBase<QualityUniqueEvaluator, QualityUniqueEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityUniqueEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityUniqueEvaluatorFactory(ILogger<QualityUniqueEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(22002)]
    protected override IGenericMessage? Refusal(QualityUniqueEvaluationConfiguration configuration) => FieldRefusal(configuration, configuration.FieldName);

    /// <inheritdoc/>
    protected override QualityUniqueEvaluator Build(QualityUniqueEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<QualityUniqueEvaluator>());
}
