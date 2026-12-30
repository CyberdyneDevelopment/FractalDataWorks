using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations.QualityDistinctCountInRange;

/// <summary>The factory of the DistinctCountInRange quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityDistinctCountInRangeEvaluatorFactory : QualityEvaluatorFactoryBase<QualityDistinctCountInRangeEvaluator, QualityDistinctCountInRangeEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityDistinctCountInRangeEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityDistinctCountInRangeEvaluatorFactory(ILogger<QualityDistinctCountInRangeEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(22005, 22013)]
    [ReturnsResultCodeRange(22002, 22003)]
    protected override IGenericMessage? Refusal(QualityDistinctCountInRangeEvaluationConfiguration configuration)
    {
        if (FieldRefusal(configuration, configuration.FieldName) is { } field)
        {
            return field;
        }

        return CountLimitsRefusal(configuration, nameof(configuration.MinCount), configuration.MinCount, nameof(configuration.MaxCount), configuration.MaxCount);
    }

    /// <inheritdoc/>
    protected override QualityDistinctCountInRangeEvaluator Build(QualityDistinctCountInRangeEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<QualityDistinctCountInRangeEvaluator>());
}
