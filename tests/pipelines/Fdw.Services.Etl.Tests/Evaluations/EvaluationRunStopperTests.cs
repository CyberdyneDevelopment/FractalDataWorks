using System;
using System.Threading;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Evaluations;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// Tests for stopping a run for an evaluation (FDW-3865): the run this host holds is cancelled and remembers why, only the first reason counts, a person's cancel or a
/// time limit that came first is not overwritten, and a run the host does not hold is a failure.
/// </summary>
public sealed class EvaluationRunStopperTests
{
    private static (PipelineRunControl Control, PipelineRunHandle Run, CancellationTokenSource Stopping) Held()
    {
        var control = new PipelineRunControl();
        var stopping = new CancellationTokenSource();
        return (control, control.Register(Guid.NewGuid(), stopping.Token), stopping);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AHeldRunIsCancelledAndKeepsTheEvaluationsReason()
    {
        var (control, run, stopping) = Held();
        using (stopping)
        using (run)
        {
            var result = await new EvaluationRunStopper(control).Stop(run.ExecutionId, "rejected is 60 on load/clean", TestContext.Current.CancellationToken);

            result.IsSuccess.ShouldBeTrue();
            run.Token.IsCancellationRequested.ShouldBeTrue();
            run.IsCancelled.ShouldBeTrue();
            run.IsEvaluationStopped.ShouldBeTrue();
            run.EvaluationReason.ShouldBe("rejected is 60 on load/clean");
            run.IsTimedOut.ShouldBeFalse();
            stopping.IsCancellationRequested.ShouldBeFalse();
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task OnlyTheFirstEvaluationReasonCounts()
    {
        var (control, run, stopping) = Held();
        using (stopping)
        using (run)
        {
            var stopper = new EvaluationRunStopper(control);
            await stopper.Stop(run.ExecutionId, "first", TestContext.Current.CancellationToken);
            var second = await stopper.Stop(run.ExecutionId, "second", TestContext.Current.CancellationToken);

            second.IsSuccess.ShouldBeTrue();
            run.EvaluationReason.ShouldBe("first");
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunAPersonAlreadyCancelledIsNotRelabelledAsAEvaluationStop()
    {
        var (control, run, stopping) = Held();
        using (stopping)
        using (run)
        {
            control.Cancel(run.ExecutionId).IsSuccess.ShouldBeTrue();

            var result = await new EvaluationRunStopper(control).Stop(run.ExecutionId, "late", TestContext.Current.CancellationToken);

            result.IsSuccess.ShouldBeTrue();
            run.IsEvaluationStopped.ShouldBeFalse();
            run.EvaluationReason.ShouldBeNull();
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunTheHostDoesNotHoldIsAFailure()
    {
        var result = await new EvaluationRunStopper(new PipelineRunControl()).Stop(Guid.NewGuid(), "reason", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-40994");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ABlankReasonIsRefusedNotStored()
    {
        var (control, run, stopping) = Held();
        using (stopping)
        using (run)
        {
            Should.Throw<ArgumentException>(() => new EvaluationRunStopper(control).Stop(run.ExecutionId, " "));

            run.IsCancelled.ShouldBeFalse();
        }
    }
}
