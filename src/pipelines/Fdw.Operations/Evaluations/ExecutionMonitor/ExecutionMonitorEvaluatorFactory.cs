using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// Builds the evaluators of ExecutionMonitor evaluations (FDW-9502). The expectation source is found once, here: a stored row whose source is no option, or whose members do
/// not fit it, is refused, never given a stand-in. The window is read when an evaluator measures, since it is another evaluation that can change.
/// </summary>
public sealed class ExecutionMonitorEvaluatorFactory : EvaluatorFactoryBase<ExecutionMonitorEvaluator, ExecutionMonitorEvaluationConfiguration>
{
    private readonly IExecutionTracker _executions;
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorEvaluatorFactory"/> class.</summary>
    /// <param name="executions">The executions contract the evaluators read.</param>
    /// <param name="evaluations">Reads the DateWindow evaluation a window refers to.</param>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public ExecutionMonitorEvaluatorFactory(IExecutionTracker executions, IEvaluationConfigurationProvider evaluations, ILogger<ExecutionMonitorEvaluatorFactory> logger)
        : base(logger)
    {
        _executions = executions;
        _evaluations = evaluations;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result<ExecutionMonitorEvaluator> Create(ExecutionMonitorEvaluationConfiguration configuration)
    {
        var expectation = ExecutionMonitorChecks.Expectation(configuration, Logger);
        return !expectation.HasSucceeded(out _) ? expectation.PassUp<ExecutionMonitorEvaluator>() : base.Create(configuration);
    }

    /// <inheritdoc/>
    protected override ExecutionMonitorEvaluator Build(ExecutionMonitorEvaluationConfiguration configuration)
        => new(configuration, ExpectationSources.ByName(configuration.ExpectationSource), _executions, _evaluations, Logger.ForOwner<ExecutionMonitorEvaluator>());
}
