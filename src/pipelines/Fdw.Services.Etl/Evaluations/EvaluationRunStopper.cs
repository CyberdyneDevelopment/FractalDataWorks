using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Execution;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Stops a run on the ETL host for the StopRun escalation (FDW-3865): the run is the one this host holds, and it ends the way a cancelled run does (FDW-3784), with the
/// code <c>EvaluationStopped</c> and the evaluation's reason as its message.
/// </summary>
public sealed class EvaluationRunStopper : IRunStopper
{
    private readonly PipelineRunControl _control;

    /// <summary>Initializes a new instance of the <see cref="EvaluationRunStopper"/> class.</summary>
    /// <param name="control">What the host holds of each run it has queued.</param>
    public EvaluationRunStopper(PipelineRunControl control)
    {
        _control = control;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(40994, 40997)]
    public Task<Result> Stop(Guid runId, string reason, CancellationToken cancellationToken = default) =>
        Task.FromResult(_control.StopForEvaluation(runId, reason));
}
