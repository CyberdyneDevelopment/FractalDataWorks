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
    /// <param name="component">The component.</param>
    /// <param name="ports">The component's ports.</param>
    /// <param name="subject">Which component of which run it is, as the subject of its evaluations.</param>
    /// <param name="evaluations">The evaluations of components.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the run and the judging.</param>
    /// <returns>
    /// What the evaluations came to; an unmet evaluation is not a failure, and figures that could not be judged are listed, so a component that succeeded is not
    /// answered as a failure for them. A component that fails answers its failure, after its figures were judged, with the findings in its details
    /// (<see cref="EvaluatedFailures.FindingsOf"/>). A cancelled run is not judged.
    /// </returns>
    public static async Task<IGenericResult<EvaluationFindings>> Evaluate(
        this IFlowComponent component, IFlowPorts ports, ComponentRunSubject subject, IEvaluations<ComponentRun> evaluations,
        ILogger? logger = null, CancellationToken cancellationToken = default)
    {
        var log = logger ?? NullLogger.Instance;
        var counted = new CountingFlowPorts(ports);
        var started = Stopwatch.GetTimestamp();
        var ran = await Ran(component, counted, log, cancellationToken).ConfigureAwait(false);
        if (!ran.IsSuccess && cancellationToken.IsCancellationRequested)
        {
            return ran.ToNewResult<EvaluationFindings>();
        }

        var judged = await evaluations.Judge(counted.RunOf(component, Stopwatch.GetElapsedTime(started), ran.IsSuccess ? null : ran, subject), cancellationToken).ConfigureAwait(false);
        if (!judged.IsSuccess && cancellationToken.IsCancellationRequested)
        {
            return judged.ToNewResult<EvaluationFindings>();
        }

        if (!judged.IsSuccess)
        {
            RunEvaluationLog.ReportFailed(log, subject.Name, judged.FailureReason().Message);
        }

        var findings = new RunEvaluationFindings();
        findings.Add(subject.Name, judged);
        return ran.IsSuccess
            ? GenericResult<EvaluationFindings>.Success(findings.Snapshot())
            : EvaluatedFailures.Carrying<EvaluationFindings>(ran, findings.Snapshot());
    }

    // Runs the component; one that throws answers a failure with its coded message, as it ends a flow. A cancel by the caller stays a cancel.
    private static async Task<IGenericResult> Ran(IFlowComponent component, CountingFlowPorts ports, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            return await component.Run(ports, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return GenericResult.Failure(RunEvaluationLog.ComponentThrew(logger, ex, component.Name));
        }
    }
}
