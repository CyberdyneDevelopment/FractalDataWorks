using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// Runs steps one after another, each only when the one before has finished (FDW-1403): the barrier between stages.
/// </summary>
internal static class FlowSequence
{
    /// <summary>Runs the steps in order and stops at the first failure.</summary>
    /// <param name="steps">The steps.</param>
    /// <param name="context">What they run against.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>Success, or the first step's failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Run(IReadOnlyList<IFlowStep> steps, FlowStepContext context, CancellationToken cancellationToken)
    {
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await RunReported(step, context, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return result;
            }
        }

        return Result.Succeeded();
    }

    /// <summary>Runs the body of a loop once and records the round, "Round 1", "Round 2", under the loop's record (FDW-2060).</summary>
    /// <param name="body">The steps of the loop's body.</param>
    /// <param name="context">What the body runs against; its report parent is the loop's record.</param>
    /// <param name="round">The round's number, from 1.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>Success, or the first step's failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> RunRound(IReadOnlyList<IFlowStep> body, FlowStepContext context, int round, CancellationToken cancellationToken)
    {
        if (context.Reporter is not { } reporter)
        {
            return await Run(body, context, cancellationToken).ConfigureAwait(false);
        }

        // Why the run makes the round's id (FDW-9639): the record is written in the background, and the steps of the round name it as their parent before it is.
        var record = Guid.CreateVersion7();
        await reporter.StepStarting(record, $"Round {round}", context.ReportParent, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await Run(body, context.WithReportParent(record), cancellationToken).ConfigureAwait(false);
            await Finished(reporter, record, result, HostStopped(context), cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (OperationCanceledException)
        {
            if (!HostStopped(context))
            {
                await reporter.StepCancelled(record, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    // A tracked run records each step as a stage under the step it runs in. A step whose record could not be written still runs: the
    // record observes the run, it is not part of it (the reporter logs it, and skips what belongs to it).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> RunReported(IFlowStep step, FlowStepContext context, CancellationToken cancellationToken)
    {
        // Why a level is not a record of its own (FDW-2060): it records its stages, one for each stage number, under the step it runs in.
        if (step is FlowStageStep)
        {
            return await step.Run(context, cancellationToken).ConfigureAwait(false);
        }

        // A step is taken from the run's step limit before it runs (FDW-6141); a level is not a step, as it is not a record, so it takes none.
        if (context.StepLimit is { } limit)
        {
            var taken = limit.TakeStep(step.Name);
            if (!taken.IsSuccess)
            {
                return taken;
            }
        }

        // The person the run is for follows it step by step (FDW-6140): the start and the end of each step are pieces of the run's stream, and a piece that cannot be kept fails the step, never goes missing.
        var started = await Piece(context, RunStreamKinds.StepStarted, step.Name, null, cancellationToken).ConfigureAwait(false);
        if (!started.IsSuccess)
        {
            return started;
        }

        var run = await RunRecorded(step, context, cancellationToken).ConfigureAwait(false);
        var ended = await Piece(context, RunStreamKinds.StepEnded, step.Name, run.IsSuccess ? "Succeeded" : "Failed", cancellationToken).ConfigureAwait(false);
        if (ended.IsSuccess)
        {
            return run;
        }

        return run.IsSuccess ? ended : Both(run, ended);
    }

    // The step's own result, a failure or a cancel, followed by why its end was not kept.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(run), nameof(ended))]
    private static Result Both(Result run, Result ended)
    {
        var both = run;
        foreach (var message in ended.Messages)
        {
            both = both.Caused(message);
        }

        return both;
    }

    // One piece of the run's stream; a run that keeps none, or acts as no person, writes none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Task<Result> Piece(FlowStepContext context, string kind, string step, string? text, CancellationToken cancellationToken) =>
        context.Stream is { } stream && context.Identity is { } identity
            ? stream.Write(identity, kind, step, text, cancellationToken)
            : Task.FromResult<Result>(Result.Succeeded());

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> RunRecorded(IFlowStep step, FlowStepContext context, CancellationToken cancellationToken)
    {
        if (context.Reporter is not { } reporter)
        {
            return await step.Run(context, cancellationToken).ConfigureAwait(false);
        }

        // Why the run makes the step's id (FDW-9639): the record is written in the background, and what runs under the step names it as its parent before it is.
        var stage = Guid.CreateVersion7();
        await reporter.StepStarting(stage, step.Name, context.ReportParent, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await step.Run(context.WithReportParent(stage), cancellationToken).ConfigureAwait(false);
            await Finished(reporter, stage, result, HostStopped(context), cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (OperationCanceledException)
        {
            if (!HostStopped(context))
            {
                await reporter.StepCancelled(stage, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    // Why a failure under a cancel is reported as a cancel (FDW-3784): a step that answers its caller's cancel with a failed result, and not by throwing, was
    // cancelled and did not fail; its record says so, and says it without the cancelled token, which would refuse the write.
    // A host stop leaves the record open (FDW-3880): the host closes everything still open under the run Interrupted.
    // Why the time is taken here (FDW-9639): the step has just ended, and its record, written later, keeps this end.
    private static Task Finished(IFlowReporter reporter, Guid record, Result result, bool hostStopped, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested && result.IsFailure
            ? hostStopped ? Task.CompletedTask : reporter.StepCancelled(record, DateTimeOffset.UtcNow, CancellationToken.None)
            : reporter.StepFinished(record, result, DateTimeOffset.UtcNow, cancellationToken);

    // Whether the run's token ended because the host is stopping and no person cancelled the run (FDW-3880).
    private static bool HostStopped(FlowStepContext context) => context.PauseGate?.StoppedWithHost == true;
}
