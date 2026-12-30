using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations.QualityInRange;

/// <summary>The factory of the InRange quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityInRangeEvaluatorFactory : QualityEvaluatorFactoryBase<QualityInRangeEvaluator, QualityInRangeEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityInRangeEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityInRangeEvaluatorFactory(ILogger<QualityInRangeEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(22002, 22005)]
    protected override IGenericMessage? Refusal(QualityInRangeEvaluationConfiguration configuration)
    {
        if (FieldRefusal(configuration, configuration.FieldName) is { } field)
        {
            return field;
        }

        if (configuration.MinValue is null && configuration.MaxValue is null)
        {
            return QualityEvaluationLog<Operations.Evaluations.EvaluatorFactoryBase<QualityInRangeEvaluator, QualityInRangeEvaluationConfiguration>>.LimitsNotStated(Logger, configuration.Name, configuration.Implementation);
        }

        if (!QualityRowValues.TryLimit(configuration.MinValue, out var lowest))
        {
            return QualityEvaluationLog<Operations.Evaluations.EvaluatorFactoryBase<QualityInRangeEvaluator, QualityInRangeEvaluationConfiguration>>.LimitNotANumber(Logger, configuration.Name, nameof(configuration.MinValue), configuration.MinValue!);
        }

        if (!QualityRowValues.TryLimit(configuration.MaxValue, out var highest))
        {
            return QualityEvaluationLog<Operations.Evaluations.EvaluatorFactoryBase<QualityInRangeEvaluator, QualityInRangeEvaluationConfiguration>>.LimitNotANumber(Logger, configuration.Name, nameof(configuration.MaxValue), configuration.MaxValue!);
        }

        return lowest is { } low && highest is { } high && low > high
            ? QualityEvaluationLog<Operations.Evaluations.EvaluatorFactoryBase<QualityInRangeEvaluator, QualityInRangeEvaluationConfiguration>>.LimitsReversed(Logger, configuration.Name, configuration.MinValue!, configuration.MaxValue!)
            : null;
    }

    /// <inheritdoc/>
    protected override QualityInRangeEvaluator Build(QualityInRangeEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<QualityInRangeEvaluator>());
}
