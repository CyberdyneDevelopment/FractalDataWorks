using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.ScheduleFails;

/// <summary>Builds the evaluators of ScheduleFails evaluations (FDW-9494).</summary>
public sealed class ScheduleFailsEvaluatorFactory : EvaluatorFactoryBase<FailedFiresEvaluator<ScheduleFailsEvaluationConfiguration>, ScheduleFailsEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleFailsEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public ScheduleFailsEvaluatorFactory(ILogger<ScheduleFailsEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override FailedFiresEvaluator<ScheduleFailsEvaluationConfiguration> Build(ScheduleFailsEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<FailedFiresEvaluator<ScheduleFailsEvaluationConfiguration>>());
}
