using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Buffering;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>
/// Records how the steps of a run went (FDW-1602): each step as a stage of the run with its start, its end and its outcome, and what
/// each data flow did.
/// </summary>
/// <remarks>
/// <para>
/// Why a reporter and not the steps writing to the tracker: the steps run the same with or without it. A run that nobody tracks passes
/// none, and records nothing. A reporter that cannot write logs that itself and never fails the run: the report observes the run, it is
/// not part of it.
/// </para>
/// <para>
/// Every member records and returns nothing (FDW-9639), so the reporter is <see cref="BufferedAttribute"/>: a run reports through the generated
/// <c>BufferedFlowReporter</c>, which queues each record and writes the records, in the order the run reported them, while the next steps run. The
/// caller makes a step's id (<c>Guid.CreateVersion7()</c>) and names it in every record of the step. A token only ends a caller's wait for room in the
/// queue; the record is written with none, so a cancelled run's records are still written. The end of a step states when the step ended, so a record written
/// after the step ended keeps the step's own end.
/// </para>
/// </remarks>
[Buffered]
public interface IFlowReporter
{
    /// <summary>Records that a step is starting.</summary>
    /// <param name="step">The step's id, made by the caller; it is the id of the step's stage record.</param>
    /// <param name="stepName">The step's name.</param>
    /// <param name="parent">The stage record the step runs under; none for a step of the run itself.</param>
    /// <param name="cancellationToken">Ends the caller's wait to report.</param>
    /// <returns>A task that completes when the start is reported.</returns>
    Task StepStarting(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken = default);

    /// <summary>Records how a step ended.</summary>
    /// <param name="stage">The step's id, as <see cref="StepStarting"/> stated it.</param>
    /// <param name="outcome">The step's outcome.</param>
    /// <param name="endedAt">When the step ended, taken by the caller as it ends (FDW-9639): the record is written later, and keeps this time as its end.</param>
    /// <param name="cancellationToken">Ends the caller's wait to report.</param>
    /// <returns>A task that completes when the outcome is reported.</returns>
    Task StepFinished(Guid stage, IGenericResult outcome, DateTimeOffset endedAt, CancellationToken cancellationToken = default);

    /// <summary>Records that a step was cancelled before it ended.</summary>
    /// <param name="stage">The step's id, as <see cref="StepStarting"/> stated it.</param>
    /// <param name="endedAt">When the step was cancelled, taken by the caller (FDW-9639): the record is written later, and keeps this time as its end.</param>
    /// <param name="cancellationToken">Ends the caller's wait to report.</param>
    /// <returns>A task that completes when the outcome is reported.</returns>
    Task StepCancelled(Guid stage, DateTimeOffset endedAt, CancellationToken cancellationToken = default);

    /// <summary>Records what a data flow did: when each component started and ended and how many rows and batches crossed each link.</summary>
    /// <param name="stage">The stage record of the data flow step.</param>
    /// <param name="report">The report the executor returned.</param>
    /// <param name="cancellationToken">Ends the caller's wait to report.</param>
    /// <returns>A task that completes when the events are reported.</returns>
    Task FlowFinished(Guid stage, FlowRunReport report, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records what a load destination has committed to its target (FDW-3785), while the flow runs: once when the target is emptied, and once after each batch that was committed.
    /// </summary>
    /// <param name="stage">The stage record of the stage the destination runs in.</param>
    /// <param name="commit">What the destination has committed so far over the run.</param>
    /// <param name="cancellationToken">Ends the caller's wait to report.</param>
    /// <returns>A task that completes when the figures are reported.</returns>
    Task DestinationCommitted(Guid stage, DestinationCommit commit, CancellationToken cancellationToken = default);
}
