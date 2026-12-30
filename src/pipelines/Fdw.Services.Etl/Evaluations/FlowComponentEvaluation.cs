using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// <c>Evaluate</c> on a pipeline component (FDW-7477): runs it and judges what it reported. An extension on <see cref="IFlowComponent"/>, so every component has
/// it and none is changed. A run of a whole pipeline judges its components itself; this is for a caller that runs one component.
/// </summary>
public static class FlowComponentEvaluation
{
    /// <summary>
    /// Runs the component on the ports given, counts the rows that go through them, and judges those figures, the run time and, when it fails, the failure's code
    /// against the evaluations attached to the component, through the evaluations of components (FDW-9496). The caller owns the ports, as it does for <see cref="IFlowComponent.Run"/>.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="component">The component.</param>
    /// <param name="ports">The component's ports.</param>
    /// <param name="subject">Which component of which run it is, as the subject of its evaluations.</param>
    /// <param name="evaluations">The evaluations of components.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the run and the judging.</param>
    /// <returns>
    /// <see cref="Met"/> when no rule fired, <see cref="Unmet"/> with the rules that did: an unmet evaluation is not a failure, and figures that could not be judged
    /// are listed in both, so a component that succeeded is not answered as a failure for them. A component that fails answers its failure, after its figures
    /// were judged, with the findings in its details (<see cref="EvaluatedFailures.FindingsOf"/>). A cancelled run is not judged, and its answer has no findings.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Evaluated> Evaluate<TOwner>(
        this IFlowComponent component, IFlowPorts ports, ComponentRunSubject subject, IEvaluations<ComponentRun> evaluations,
        ILogger<TOwner>? logger = null, CancellationToken cancellationToken = default)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        var counted = new CountingFlowPorts(ports);
        var started = Stopwatch.GetTimestamp();
        var ran = await Ran(component, counted, log, cancellationToken).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested && ran is Failure failedRun)
        {
            return failedRun;
        }

        if (cancellationToken.IsCancellationRequested && ran is Cancelled cancelledRun)
        {
            return cancelledRun;
        }

        var judged = await evaluations.Judge(counted.RunOf(component, Stopwatch.GetElapsedTime(started), ran, subject), cancellationToken).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested && judged is Failure failedJudging)
        {
            return failedJudging;
        }

        if (cancellationToken.IsCancellationRequested && judged is Cancelled cancelledJudging)
        {
            return cancelledJudging;
        }

        var findings = new RunEvaluationFindings();
        findings.Add(subject.Name, judged);

        // Why a judging cancelled without the caller's cancel goes on like a failed one: a cancel is never an Evaluation's answer, only an escalation's
        // (FDW-7475), and the evaluator is the host's code, which can answer a cancel of its own. Its figures are listed as not judged (Add lists any
        // judging that did not succeed) and the component's own answer stands, as a run of the whole pipeline lists them. The path is its own exit, so
        // the cancel never reaches a success built from it: the answer is made from the run alone.
        if (judged.IsCancelled)
        {
            RunEvaluationLog<TOwner>.ReportFailed(log, subject.Name, judged.CurrentMessage ?? string.Empty);
            return Evaluated.Of(ran, findings.Snapshot());
        }

        if (judged.IsFailure)
        {
            // The component has run: its own answer stands, and the findings list the judging as not made.
            judged.LogAndEnd(reason => RunEvaluationLog<TOwner>.ReportFailed(log, subject.Name, reason.Message));
        }

        return Evaluated.Of(ran, findings.Snapshot());
    }

    // Runs the component; one that throws answers a failure with its coded message, as it ends a flow. A cancel by the caller stays a cancel.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> Ran<TOwner>(IFlowComponent component, CountingFlowPorts ports, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        try
        {
            return await component.Run(ports, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure.From(RunEvaluationLog<TOwner>.ComponentThrew(logger, ex, component.Name));
        }
    }
}
