using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityNotNull;

/// <summary>The factory of the NotNull quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityNotNullEvaluatorFactory : QualityEvaluatorFactoryBase<QualityNotNullEvaluator, QualityNotNullEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityNotNullEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityNotNullEvaluatorFactory(ILogger<QualityNotNullEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override IGenericMessage? Refusal(QualityNotNullEvaluationConfiguration configuration) => FieldRefusal(configuration, configuration.FieldName);

    /// <inheritdoc/>
    protected override QualityNotNullEvaluator Build(QualityNotNullEvaluationConfiguration configuration) => new(configuration, Logger);
}
