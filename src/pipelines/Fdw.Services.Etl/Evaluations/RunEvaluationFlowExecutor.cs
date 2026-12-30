using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Wraps the flow executor of one pipeline run so that what each component of a flow took in, passed on, rejected and how long it ran is reported to the
/// evaluations of components as it finishes (FDW-3865, FDW-9496). It tells the progress the caller set, then waits for the reports it queued before it answers.
/// </summary>
public sealed class RunEvaluationFlowExecutor : IFlowExecutor
{
    private readonly IFlowExecutor _inner;
    private readonly string _pipelineName;
    private readonly Guid _tenantId;
    private readonly Guid? _runId;
    private readonly IReadOnlyDictionary<string, Guid> _componentIds;
    private readonly IEvaluations<ComponentRun> _evaluations;
    private readonly TimeSpan _drainLimit;
    private readonly ILogger<Graphs.GraphPipeline> _logger;
    private readonly TimeProvider _clock;
    private readonly RunEvaluationFindings? _findings;

    /// <summary>Initializes a new instance of the <see cref="RunEvaluationFlowExecutor"/> class.</summary>
    /// <param name="inner">The executor that runs the flow.</param>
    /// <param name="pipelineName">The pipeline's name.</param>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="runId">The run's identifier, or <see langword="null"/> when the run has none.</param>
    /// <param name="componentIds">The identifier of each component of the graph by its name.</param>
    /// <param name="evaluations">The evaluations of components.</param>
    /// <param name="drainLimit">How long the end of the run waits for the reports to be made (FDW-7424): the limit the pipeline type declares; more than zero.</param>
    /// <param name="clock">The clock the moment each figure is judged at is read from (FDW-9493).</param>
    /// <param name="logger">The logger.</param>
    /// <param name="findings">Collects what the judging came to, for an <c>Evaluate</c> (FDW-7477); none for a run that only executes.</param>
    public RunEvaluationFlowExecutor(
        IFlowExecutor inner, string pipelineName, Guid tenantId, Guid? runId, IReadOnlyDictionary<string, Guid> componentIds, IEvaluations<ComponentRun> evaluations, TimeSpan drainLimit, TimeProvider clock, ILogger<Graphs.GraphPipeline> logger,
        RunEvaluationFindings? findings = null)
    {
        _findings = findings;
        _inner = inner;
        _drainLimit = drainLimit;
        ArgumentException.ThrowIfNullOrWhiteSpace(pipelineName);
        _pipelineName = pipelineName;
        _tenantId = tenantId;
        _runId = runId;
        _componentIds = componentIds;
        _evaluations = evaluations;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<FlowRunReport>> Run(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
    {
        var outcome = await Execute(graph, options, cancellationToken).ConfigureAwait(false);
        return !outcome.Result.IsSuccess || outcome.Report is not { } report
            ? outcome.Result.PassUp<FlowRunReport>()
            : Result<FlowRunReport>.Succeeded(report);
    }

    /// <inheritdoc/>
    public async Task<FlowRunOutcome> Execute(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
    {
        using var progress = new RunEvaluationProgress(_pipelineName, _tenantId, _runId, _componentIds, _evaluations, options.Progress, _drainLimit, _clock, _logger, _findings);
        try
        {
            return await _inner.Execute(graph, options.WithProgress(progress), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Why drained when the run throws too: the consumer ends only when the queue is completed, and a run that threw would otherwise leave it waiting for ever.
            // The wait is bounded by the drain limit, so an evaluation that does not answer cannot hold the end of the run (FDW-7424).
            await progress.Drain().ConfigureAwait(false);
        }
    }
}
