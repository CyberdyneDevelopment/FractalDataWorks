using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityRowCountInRange;

/// <summary>The factory of the RowCountInRange quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityRowCountInRangeEvaluatorFactory : QualityEvaluatorFactoryBase<QualityRowCountInRangeEvaluator, QualityRowCountInRangeEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityRowCountInRangeEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityRowCountInRangeEvaluatorFactory(ILogger<QualityRowCountInRangeEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override IGenericMessage? Refusal(QualityRowCountInRangeEvaluationConfiguration configuration) => CountLimitsRefusal(configuration, nameof(configuration.MinRows), configuration.MinRows, nameof(configuration.MaxRows), configuration.MaxRows);

    /// <inheritdoc/>
    protected override QualityRowCountInRangeEvaluator Build(QualityRowCountInRangeEvaluationConfiguration configuration) => new(configuration, Logger);
}
