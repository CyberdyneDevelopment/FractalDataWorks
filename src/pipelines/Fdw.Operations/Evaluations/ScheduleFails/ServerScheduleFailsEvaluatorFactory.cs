using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.ScheduleFails;

/// <summary>Builds the evaluators of ServerScheduleFails evaluations (FDW-9494).</summary>
public sealed class ServerScheduleFailsEvaluatorFactory : EvaluatorFactoryBase<FailedFiresEvaluator<ServerScheduleFailsEvaluationConfiguration>, ServerScheduleFailsEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ServerScheduleFailsEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public ServerScheduleFailsEvaluatorFactory(ILogger<ServerScheduleFailsEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override FailedFiresEvaluator<ServerScheduleFailsEvaluationConfiguration> Build(ServerScheduleFailsEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<FailedFiresEvaluator<ServerScheduleFailsEvaluationConfiguration>>());
}
