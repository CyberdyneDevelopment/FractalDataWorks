using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Etl.Execution;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for the pipeline run scheduler (FDW-3085): nothing a run writes holds it (FDW-9066), the server and tenant limits cap how many are in flight, a run that waits for the pipeline
/// it started hands its place back (FDW-1511). A pipeline's cap (FDW-3117) caps how many of its runs are in flight, and a pipeline that refuses
/// refuses a run past it.
/// </summary>
public sealed class PipelineRunSchedulerTests
{
    // Why two times: a run that must start does so as soon as the scheduler lets it, so the wait for "it started" is a guard that only a
    // broken scheduler reaches and a slow machine cannot (the wait ends at once when the run starts). A run that must NOT start is watched
    // for a short time: that wait can only miss a bug, never fail a correct run, so it may be short.
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(150);

    private static PipelineRunIdentity Run(Guid? tenantId = null, string pipeline = "Pipeline") => new(Guid.NewGuid(), Guid.NewGuid(), pipeline, tenantId);

    private static PipelineRunClaim Claim(int server = 8, int tenant = 8, Guid? tenantId = null, PipelineRunCap? cap = null) =>
        PipelineRunClaim.Of(Run(tenantId), new PipelineRunLimitValues(server, tenant), cap);

    private static PipelineRunCap Cap(string pipeline, int limit, bool refuses = false) => new(string.Concat("pipeline/", pipeline), limit, refuses);

    private static Task<bool> Started(Task<PipelineRunPlace> entering) => Ended(entering, Guard);

    private static async Task<bool> StillWaiting(Task<PipelineRunPlace> entering) => !await Ended(entering, Short).ConfigureAwait(false);

    private static async Task<bool> Ended(Task<PipelineRunPlace> entering, TimeSpan within)
    {
        using var stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var first = await Task.WhenAny(entering, Task.Delay(within, stopWaiting.Token)).ConfigureAwait(false);
        await stopWaiting.CancelAsync().ConfigureAwait(false);
        return first == entering;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task RunsThatStateNoCapRunAtTheSameTime()
    {
        // FDW-8763: nothing makes a run take the whole host, so two of them are in flight together.
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var first = scheduler.Enter(Claim(), TestContext.Current.CancellationToken);
        var second = scheduler.Enter(Claim(), TestContext.Current.CancellationToken);

        (await Started(first)).ShouldBeTrue();
        (await Started(second)).ShouldBeTrue();
        scheduler.Running.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task RunsThatWriteTheSameTableRunAtTheSameTimeBecauseAClaimStatesNoTable()
    {
        // FDW-9066: a claim carries no table, so what two runs write cannot hold either of them; only a limit, a cap or a stated key does.
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(Claim(cap: Cap("loadOrders", 2)), TestContext.Current.CancellationToken);

        var second = scheduler.Enter(Claim(cap: Cap("loadOrdersAgain", 2)), TestContext.Current.CancellationToken);

        (await Started(second)).ShouldBeTrue();
        scheduler.Running.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheServerLimitCapsHowManyRunsAreInFlight()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var first = await scheduler.Enter(Claim(server: 1), TestContext.Current.CancellationToken);

        var second = scheduler.Enter(Claim(server: 1), TestContext.Current.CancellationToken);

        (await StillWaiting(second)).ShouldBeTrue();
        scheduler.Release(first);
        (await Started(second)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheTenantLimitCapsOneTenantAndLeavesTheOthersAlone()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var tenant = Guid.NewGuid();
        await scheduler.Enter(Claim(tenant: 1, tenantId: tenant), TestContext.Current.CancellationToken);

        var sameTenant = scheduler.Enter(Claim(tenant: 1, tenantId: tenant), TestContext.Current.CancellationToken);
        var otherTenant = scheduler.Enter(Claim(tenant: 1, tenantId: Guid.NewGuid()), TestContext.Current.CancellationToken);

        (await StillWaiting(sameTenant)).ShouldBeTrue();
        (await Started(otherTenant)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task WaitingRunsStartInTheOrderTheyArrived()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var first = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        var second = scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        var third = scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);

        scheduler.Release(first);

        (await Started(second)).ShouldBeTrue();
        (await StillWaiting(third)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ALaterRunPassesAnEarlierOneThatWaitsOnAPipelineItIsNotOf()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(Claim(cap: Cap("x", 1)), TestContext.Current.CancellationToken);
        var waitsOnX = scheduler.Enter(Claim(cap: Cap("x", 1)), TestContext.Current.CancellationToken);

        var ofAnotherPipeline = scheduler.Enter(Claim(cap: Cap("y", 1)), TestContext.Current.CancellationToken);

        (await StillWaiting(waitsOnX)).ShouldBeTrue();
        (await Started(ofAnotherPipeline)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ALaterRunDoesNotPassAnEarlierRunOfItsPipelineThatWaits()
    {
        // The later run's claim states a higher limit (the setting changed while runs waited), so its cap alone would let it start; the earlier run of its pipeline goes first.
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(Claim(cap: Cap("x", 1)), TestContext.Current.CancellationToken);
        var waitsOnX = scheduler.Enter(Claim(cap: Cap("x", 1)), TestContext.Current.CancellationToken);

        var later = scheduler.Enter(Claim(cap: Cap("x", 5)), TestContext.Current.CancellationToken);

        (await StillWaiting(waitsOnX)).ShouldBeTrue();
        (await StillWaiting(later)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatWaitsForThePipelineItStartedHandsItsPlaceBackAndTakesItAgain()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var parent = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        scheduler.Hold(parent);
        var child = scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        (await StillWaiting(child)).ShouldBeTrue();

        var handedBack = scheduler.Yield(cancellationToken: TestContext.Current.CancellationToken);

        (await Started(child)).ShouldBeTrue();
        scheduler.Release(await child);
        await handedBack.DisposeAsync();
        scheduler.Running.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunCancelledWhileItWaitsToTakeItsPlaceBackLeavesTheWaitingListAtOnce()
    {
        // FDW-7431: a run that yielded its place and waits to take it back is cancelled, and does not wait for the runs ahead of it only to end.
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var parent = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        scheduler.Hold(parent);
        using var cancel = new CancellationTokenSource();
        var handedBack = scheduler.Yield(cancel.Token);
        var other = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        var takingAgain = handedBack.DisposeAsync().AsTask();
        scheduler.Waiting.ShouldBe(1);

        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => takingAgain);
        scheduler.Waiting.ShouldBe(0);
        scheduler.Release(other);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ReleasingAPlaceThatWasWithdrawnWhileTakingItBackStartsNoSecondRun()
    {
        // The invariant the old "not cancellable" comment protected: a run releases only a place it holds. A withdrawn place is in neither list, so releasing it
        // changes nothing and does not start the run behind another one that is still running.
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var parent = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        scheduler.Hold(parent);
        using var cancel = new CancellationTokenSource();
        var handedBack = scheduler.Yield(cancel.Token);
        var other = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        var behind = scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        var takingAgain = handedBack.DisposeAsync().AsTask();
        await cancel.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => takingAgain);

        scheduler.Release(parent);

        (await StillWaiting(behind)).ShouldBeTrue();
        scheduler.Running.ShouldBe(1);
        scheduler.Release(other);
        (await Started(behind)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatIsNotCancelledStillTakesItsPlaceBackInItsTurn()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var parent = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        scheduler.Hold(parent);
        using var cancel = new CancellationTokenSource();
        var handedBack = scheduler.Yield(cancel.Token);
        var other = await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        var takingAgain = handedBack.DisposeAsync().AsTask();
        await Task.Delay(Short, TestContext.Current.CancellationToken);
        takingAgain.IsCompleted.ShouldBeFalse();

        scheduler.Release(other);

        await takingAgain.WaitAsync(Guard, TestContext.Current.CancellationToken);
        scheduler.Running.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ACallerThatHoldsNoPlaceGivesNothingBack()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);

        var handle = scheduler.Yield(cancellationToken: TestContext.Current.CancellationToken);
        var other = scheduler.Enter(Claim(cap: Cap("t", 1)), TestContext.Current.CancellationToken);
        await handle.DisposeAsync();

        (await StillWaiting(other)).ShouldBeTrue();
        scheduler.Running.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatIsCancelledWhileWaitingLeavesTheQueueAndFreesTheOnesBehindIt()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var first = await scheduler.Enter(Claim(cap: Cap("x", 1)), TestContext.Current.CancellationToken);
        using var cancel = new CancellationTokenSource();
        var cancelled = scheduler.Enter(Claim(cap: Cap("x", 1)), cancel.Token);
        // Its claim states a higher limit, so only the earlier run of its pipeline that waits holds it back.
        var behind = scheduler.Enter(Claim(cap: Cap("x", 5)), TestContext.Current.CancellationToken);
        (await StillWaiting(behind)).ShouldBeTrue();

        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => cancelled);
        (await Started(behind)).ShouldBeTrue();
        scheduler.Release(first);
        scheduler.Waiting.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task RunsOfOnePipelineRunUpToItsLimitAndTheNextWaitsForOneToEnd()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var first = await scheduler.Enter(Claim(cap: Cap("monthly", 2)), TestContext.Current.CancellationToken);
        var second = scheduler.Enter(Claim(cap: Cap("monthly", 2)), TestContext.Current.CancellationToken);
        var third = scheduler.Enter(Claim(cap: Cap("monthly", 2)), TestContext.Current.CancellationToken);

        (await Started(second)).ShouldBeTrue();
        (await StillWaiting(third)).ShouldBeTrue();
        scheduler.Release(first);
        (await Started(third)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheLimitOfOnePipelineDoesNotHoldARunOfAnother()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(Claim(cap: Cap("monthly", 1)), TestContext.Current.CancellationToken);

        var other = scheduler.Enter(Claim(cap: Cap("weekly", 1)), TestContext.Current.CancellationToken);

        (await Started(other)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunPastTheLimitOfAPipelineThatRefusesIsRefusedAndNeverQueued()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var first = await scheduler.Enter(Claim(cap: Cap("monthly", 1, refuses: true)), TestContext.Current.CancellationToken);

        var refused = scheduler.Queue(Claim(cap: Cap("monthly", 1, refuses: true)));

        refused.IsRefused.ShouldBeTrue();
        refused.RefusedLimit.ShouldBe(1);
        scheduler.Waiting.ShouldBe(0);
        await Should.ThrowAsync<InvalidOperationException>(() => scheduler.Wait(refused, TestContext.Current.CancellationToken));
        scheduler.Release(first);
        scheduler.Queue(Claim(cap: Cap("monthly", 1, refuses: true))).IsRefused.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineThatRefusesCountsItsWaitingRunsAsInFlight()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(Claim(cap: Cap("monthly", 2, refuses: true)), TestContext.Current.CancellationToken);
        // The server limit holds the second run, so it waits and counts toward its pipeline's limit of two.
        var waiting = scheduler.Queue(Claim(server: 1, cap: Cap("monthly", 2, refuses: true)));
        waiting.IsRefused.ShouldBeFalse();
        scheduler.Waiting.ShouldBe(1);

        var refused = scheduler.Queue(Claim(cap: Cap("monthly", 2, refuses: true)));

        refused.IsRefused.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task RunsOfOnePipelineStartInTheOrderTheyArrivedEvenWhenALaterOneCouldStart()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var first = await scheduler.Enter(Claim(cap: Cap("monthly", 1)), TestContext.Current.CancellationToken);
        var second = scheduler.Enter(Claim(cap: Cap("monthly", 1)), TestContext.Current.CancellationToken);
        var third = scheduler.Enter(Claim(cap: Cap("monthly", 2)), TestContext.Current.CancellationToken);

        (await StillWaiting(third)).ShouldBeTrue();
        scheduler.Release(first);
        (await Started(second)).ShouldBeTrue();
        (await Started(third)).ShouldBeTrue();
    }
}
