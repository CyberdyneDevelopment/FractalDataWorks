using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations.QualityNullPercentageBelow;

/// <summary>The factory of the NullPercentageBelow quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityNullPercentageBelowEvaluatorFactory : QualityEvaluatorFactoryBase<QualityNullPercentageBelowEvaluator, QualityNullPercentageBelowEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityNullPercentageBelowEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityNullPercentageBelowEvaluatorFactory(ILogger<QualityNullPercentageBelowEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(22002, 22009)]
    protected override IGenericMessage? Refusal(QualityNullPercentageBelowEvaluationConfiguration configuration)
    {
        if (FieldRefusal(configuration, configuration.FieldName) is { } field)
        {
            return field;
        }

        return configuration.MaxPercentage is < 0 or > 100 ? QualityEvaluationLog<Operations.Evaluations.EvaluatorFactoryBase<QualityNullPercentageBelowEvaluator, QualityNullPercentageBelowEvaluationConfiguration>>.PercentageOutOfRange(Logger, configuration.Name, configuration.MaxPercentage) : null;
    }

    /// <inheritdoc/>
    protected override QualityNullPercentageBelowEvaluator Build(QualityNullPercentageBelowEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<QualityNullPercentageBelowEvaluator>());
}
