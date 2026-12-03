using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for what a pipeline run claims from the scheduler (FDW-3085, FDW-3117): a test run writes no table but still carries its pipeline's
/// cap, a pipeline that cannot be read as a graph claims no table and has no cap, an Execute SQL step claims no table and takes no lock on the host (FDW-8763), a graph that does not state its parallel runs fails the run, and
/// runs of one pipeline are held to the limit the pipeline states.
/// </summary>
public sealed class PipelineRunClaimsTests
{
    private static readonly PipelineRunLimitValues Limits = new(8, 8);
    private static readonly LoadTargetResolver NoTargets = new(null, null);

    private static PipelineExecutionRequest Request(Guid pipelineId, int? testRows = null, IReadOnlyDictionary<string, object?>? parameters = null) => new()
    {
        Parameters = parameters,
        ExecutionId = Guid.NewGuid(),
        PipelineId = pipelineId,
        PipelineName = "Monthly",
        TriggerSource = "Test",
        RunRoles = ["DataWriter"],
        TestRowsPerSource = testRows
    };

    private static GraphPipelineConfiguration Graph(int maxParallelRuns, string overflowBehavior) => new()
    {
        Name = "Monthly",
        MaxParallelRuns = maxParallelRuns,
        OverflowBehavior = overflowBehavior
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ATestRunWritesNoTableAndCarriesItsPipelinesCap()
    {
        var pipelineId = Guid.NewGuid();

        var claim = await PipelineRunClaims.For(
            Request(pipelineId, testRows: 10), Graph(3, "Refuse"), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.IsSuccess.ShouldBeTrue(claim.CurrentMessage);
        claim.Value!.WriteKeys.ShouldBeEmpty();
        claim.Value.Cap.ShouldBe(new PipelineRunCap($"pipeline/{pipelineId}", 3, true));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineThatCannotBeReadAsAGraphClaimsNoTableAndNoCap()
    {
        var claim = await PipelineRunClaims.For(
            Request(Guid.NewGuid()), Mock.Of<IPipelineImplementationConfiguration>(), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.IsSuccess.ShouldBeTrue(claim.CurrentMessage);
        claim.Value!.WriteKeys.ShouldBeEmpty();
        claim.Value.Cap.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineWithAnExecuteSqlStepClaimsNoTableAndNoLockOnTheHost()
    {
        // FDW-8763: what a SQL script writes is not in the pipeline, so the step claims nothing, and the run is held back by the limits alone.
        var graph = Graph(3, "Queue");
        graph.Components.Add(new PipelineComponentConfiguration { Name = "rebuild", ComponentType = "ExecuteSql", DataStoreName = "Warehouse", ScriptText = "UPDATE dbo.Totals SET Done = 1" });

        var claim = await PipelineRunClaims.For(Request(Guid.NewGuid()), graph, NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.IsSuccess.ShouldBeTrue(claim.CurrentMessage);
        claim.Value!.WriteKeys.ShouldBeEmpty();
        claim.Value.ServerLimit.ShouldBe(8);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TwoPipelinesWithExecuteSqlStepsAreInFlightTogether()
    {
        // FDW-8763: each pipeline's claim is worked out from its own graph, and the scheduler starts both at once.
        var claims = new List<PipelineRunClaim>();
        foreach (var name in new[] { "Rebuild totals", "Rebuild balances" })
        {
            var graph = Graph(3, "Queue");
            graph.Components.Add(new PipelineComponentConfiguration { Name = name, ComponentType = "ExecuteSql", DataStoreName = "Warehouse", ScriptText = "UPDATE dbo.Totals SET Done = 1" });
            var claim = await PipelineRunClaims.For(Request(Guid.NewGuid()), graph, NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);
            claim.IsSuccess.ShouldBeTrue(claim.CurrentMessage);
            claims.Add(claim.Value!);
        }

        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(claims[0], TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await scheduler.Enter(claims[1], TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        scheduler.Running.ShouldBe(2);
        scheduler.Waiting.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task UsesThatCannotBeReadForTheRunsValuesFailTheClaimNamingTheVariableAndTakeNoLock()
    {
        // FDW-8763: a graph whose values cannot be rendered used to become a host lock; now its own failure is the claim's, and the run does not start.
        var graph = Graph(3, "Queue");
        graph.Variables.Add(new PipelineVariableConfiguration { Name = "Count", DataType = "Int32", ValueText = "seven" });
        graph.Components.Add(new PipelineComponentConfiguration { Name = "src", ComponentType = "DataSetSource", DataSetName = "{{Count}}", BatchSize = 2 });

        var claim = await PipelineRunClaims.For(Request(Guid.NewGuid()), graph, NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.IsFailure.ShouldBeTrue();
        claim.CurrentMessage.ShouldNotBeNull().ShouldContain("Count");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ADestinationThatDoesNotResolveToOneContainerFailsTheClaimWithItsCodeAndTakesNoLock()
    {
        // FDW-8763: no substitute for the claim that cannot be worked out: the run does not start, and no whole-host claim is made in its place.
        var graph = Graph(3, "Queue");
        graph.Components.Add(new PipelineComponentConfiguration { Name = "orders", ComponentType = "ContainerDestination", DataStoreName = "Warehouse", PathName = "dbo", ContainerName = "Orders" });

        var claim = await PipelineRunClaims.For(Request(Guid.NewGuid()), graph, NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.IsFailure.ShouldBeTrue();
        claim.Messages.Select(message => message.Code).ShouldContain("PIPELINERUN-22108");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineThatQueuesCarriesACapThatDoesNotRefuse()
    {
        var pipelineId = Guid.NewGuid();

        var claim = await PipelineRunClaims.For(
            Request(pipelineId, testRows: 1), Graph(1, "Queue"), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.Value!.Cap.ShouldBe(new PipelineRunCap($"pipeline/{pipelineId}", 1, false));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AClaimCarriesTheKeyThePipelinesTemplateStatesOverTheRunsParameters()
    {
        var pipeline = new GraphPipelineConfiguration { Name = "Monthly", MaxParallelRuns = 1, OverflowBehavior = "Queue", ClaimKeyTemplate = "chat:{{conversation}}" };

        var claim = await PipelineRunClaims.For(
            Request(Guid.NewGuid(), testRows: 1, new Dictionary<string, object?> { ["conversation"] = "c-9" }), pipeline, NoTargets, Limits, NullLogger.Instance,
            TestContext.Current.CancellationToken);

        claim.Value.ShouldNotBeNull().StatedKey.ShouldBe("chat:c-9");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(null)]
    [InlineData("{{conversation}}")]
    public async Task AClaimCarriesNoKeyWhenThePipelineStatesNoneOrTheRunStatesNoTextForItsTemplate(string? template)
    {
        var pipeline = new GraphPipelineConfiguration { Name = "Monthly", MaxParallelRuns = 1, OverflowBehavior = "Queue", ClaimKeyTemplate = template };

        var claim = await PipelineRunClaims.For(
            Request(Guid.NewGuid(), testRows: 1), pipeline, NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.IsSuccess.ShouldBeTrue(claim.CurrentMessage);
        claim.Value.ShouldNotBeNull().StatedKey.ShouldBeNull();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(0, "Queue", "maxParallelRuns")]
    [InlineData(-2, "Refuse", "maxParallelRuns")]
    [InlineData(1, "", "overflowBehavior")]
    [InlineData(1, "Delay", "overflowBehavior")]
    public async Task AGraphThatDoesNotStateItsParallelRunsFailsTheRunNamingTheValue(int maxParallelRuns, string overflowBehavior, string value)
    {
        var claim = await PipelineRunClaims.For(
            Request(Guid.NewGuid(), testRows: 1), Graph(maxParallelRuns, overflowBehavior), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken);

        claim.IsFailure.ShouldBeTrue();
        var message = claim.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain(value);
        message.ShouldContain("Monthly");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TwoRunsOfAPipelineLimitedToOneTakeTurnsAndARunOfAnotherDoesNot()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var monthly = Guid.NewGuid();
        var first = await scheduler.Enter(
            (await PipelineRunClaims.For(Request(monthly, 1), Graph(1, "Queue"), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken)).Value!,
            TestContext.Current.CancellationToken);

        var again = scheduler.Enter(
            (await PipelineRunClaims.For(Request(monthly, 1), Graph(1, "Queue"), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken)).Value!,
            TestContext.Current.CancellationToken);
        var other = scheduler.Enter(
            (await PipelineRunClaims.For(Request(Guid.NewGuid(), 1), Graph(1, "Queue"), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken)).Value!,
            TestContext.Current.CancellationToken);

        // A run that must start is waited for up to a guard only a broken scheduler reaches (the wait ends at once when it starts); a run that
        // must not start is watched for a short time, which can only miss a bug and never fail a correct run.
        await other.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        (await Task.WhenAny(again, Task.Delay(150, TestContext.Current.CancellationToken))).ShouldNotBe(again);
        scheduler.Release(first);
        await again.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineLimitedToTwoRunsTwoAtOnceAndRefusesTheThird()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var monthly = Guid.NewGuid();
        var claim = (await PipelineRunClaims.For(Request(monthly, 1), Graph(2, "Refuse"), NoTargets, Limits, NullLogger.Instance, TestContext.Current.CancellationToken)).Value!;
        await scheduler.Enter(claim, TestContext.Current.CancellationToken);
        await scheduler.Enter(claim, TestContext.Current.CancellationToken);

        var third = scheduler.Queue(claim);

        third.IsRefused.ShouldBeTrue();
        third.RefusedLimit.ShouldBe(2);
        scheduler.Running.ShouldBe(2);
    }
}
