using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineRunStarts.feature that check a pipeline's parameter names, wait for a run started, and hand a run's place back while it waits
/// (FDW-1381). They replace xUnit cases this project held for the starter (FDW-9523).
/// </summary>
[Binding]
internal sealed class RunStartWaitSteps(RunStarterScenario scenario)
{
    [When("the pipeline {string} is checked for the parameter names {string}")]
    public async Task ThePipelineIsChecked(string pipeline, string names)
        => scenario.Checks[pipeline] = await scenario.Starter.Check(pipeline, Names(names), TestContext.Current.CancellationToken);

    [When("the pipeline {string} is checked for each list of parameter names")]
    public async Task ThePipelineIsCheckedForEachList(string pipeline, DataTable lists)
    {
        foreach (var row in lists.Rows)
        {
            scenario.CheckedLists.Add(await scenario.Starter.Check(pipeline, Names(row["names"]), TestContext.Current.CancellationToken));
        }
    }

    [Then("the check of {string} is refused, stating {string}")]
    public void TheCheckIsRefusedStating(string pipeline, string text)
    {
        Assert.True(scenario.Checks[pipeline].IsFailure);
        Assert.Contains(text, Assert.IsType<string>(scenario.Checks[pipeline].CurrentMessage), StringComparison.Ordinal);
    }

    [Then("the check of {string} is refused, its first failure with the code {string}")]
    public void TheCheckIsRefusedWithTheCode(string pipeline, string code)
    {
        Assert.True(scenario.Checks[pipeline].IsFailure);
        Assert.Equal(code, scenario.Checks[pipeline].FirstFailureMessage()?.Code);
    }

    [Then("the checks answer, in turn, {string}")]
    public void TheChecksAnswer(string answers)
        => Assert.Equal(answers, string.Join(", ", scenario.CheckedLists.Select(check => check.IsSuccess ? "success" : "failure")));

    [Given("the completion signaler answers that the run started succeeded")]
    public void TheSignalerAnswersSucceeded() => scenario.Signaler.Setup(s => s.Await(RunStarterScenario.Child, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

    [When("the run started is awaited")]
    public async Task TheRunStartedIsAwaited() => scenario.Waited = await scenario.Starter.Await(RunStarterScenario.Child, TestContext.Current.CancellationToken);

    [Then("the wait answers that the run succeeded")]
    public void TheWaitAnswersSucceeded() => Assert.True(scenario.Waited is { IsSuccess: true });

    [Given("a run of the pipeline {string}, capped at one run at a time, has taken its place")]
    public async Task ARunHasTakenItsPlace(string pipeline)
    {
        // The limits allow four runs, so only the cap of one on the pipeline keeps the run started out until the hand-back.
        scenario.Claim = PipelineRunClaim.Of(
            new PipelineRunIdentity(Guid.NewGuid(), Guid.NewGuid(), pipeline, null), new PipelineRunLimitValues(4, 4),
            new PipelineRunCap("pipeline/" + pipeline.ToLowerInvariant(), 1, false));
        scenario.Place = await scenario.Scheduler.Enter(scenario.Claim, TestContext.Current.CancellationToken);
    }

    // Why the hold is in this step (round 9, FDW-9523): the scheduler keeps the held place in an AsyncLocal, and a value an async step sets does not flow
    // back to the steps after it. Held in the Given step, the await saw no held place, handed nothing back, and the run started never got in.
    [When("the run that took its place holds it and awaits the run started")]
    public async Task TheRunHoldsItsPlaceAndAwaits()
    {
        scenario.Scheduler.Hold(scenario.Place!);
        scenario.Waited = await scenario.Starter.Await(RunStarterScenario.Child, TestContext.Current.CancellationToken);
    }

    [Given("the run started takes and leaves the same place while the completion signaler is waited on")]
    public void TheRunStartedTakesThePlaceWhileWaitedOn()
        => scenario.Signaler.Setup(s => s.Await(RunStarterScenario.Child, It.IsAny<CancellationToken>())).Returns(async () =>
        {
            scenario.ChildRanWhileWaiting = await Task.Run(TakeAndLeaveThePlace);
            return Result.Succeeded();
        });

    [Then("the run started ran while the run that started it waited")]
    public void TheRunStartedRan() => Assert.True(scenario.ChildRanWhileWaiting);

    [Then("the place is held again once the wait ends")]
    public async Task ThePlaceIsHeldAgain()
    {
        using var afterwards = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scenario.Scheduler.Enter(scenario.Claim!, afterwards.Token));
    }

    private async Task<bool> TakeAndLeaveThePlace()
    {
        // Why seconds: the run started enters as soon as the hand-back lets it, so this guard is reached only if the hand-back is broken, and a slow
        // machine cannot reach it. A short guard here failed correct runs by chance.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var place = await scenario.Scheduler.Enter(scenario.Claim!, timeout.Token);
            scenario.Scheduler.Hold(place);
            scenario.Scheduler.Release(place);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // The parameter names a step lists, comma-separated; none for an empty list.
    private static string[] Names(string names) => names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
