using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Results.Testing;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for what a pipeline run claims from the scheduler (FDW-3085, FDW-3117): a test run still carries its pipeline's cap, a pipeline that cannot be read as a graph has no cap,
/// an Execute SQL step takes no lock on the host (FDW-8763), a graph that does not state its parallel runs fails the run, runs of one pipeline are held to the limit the pipeline states,
/// and nothing a run writes holds a run back (FDW-9066): a destination that does not resolve gets its claim, and two runs that write one table start together.
/// </summary>
public sealed class PipelineRunClaimsTests
{
    private static readonly PipelineRunLimitValues Limits = new(8, 8);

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
    public void ATestRunCarriesItsPipelinesCap()
    {
        var pipelineId = Guid.NewGuid();

        var claim = PipelineRunClaims.For(Request(pipelineId, testRows: 10), Graph(3, "Refuse"), Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
        claimValue!.Cap.ShouldBe(new PipelineRunCap($"pipeline/{pipelineId}", 3, true));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void APipelineThatCannotBeReadAsAGraphHasNoCap()
    {
        var claim = PipelineRunClaims.For(Request(Guid.NewGuid()), Mock.Of<IPipelineImplementationConfiguration>(), Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
        claimValue!.Cap.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void APipelineWithAnExecuteSqlStepTakesNoLockOnTheHost()
    {
        // FDW-8763: the run is held back by the limits alone.
        var graph = Graph(3, "Queue");
        graph.Components.Add(new PipelineComponentConfiguration { Name = "rebuild", ComponentType = "ExecuteSql", DataStoreName = "Warehouse", ScriptText = "UPDATE dbo.Totals SET Done = 1" });

        var claim = PipelineRunClaims.For(Request(Guid.NewGuid()), graph, Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
        claimValue!.ServerLimit.ShouldBe(8);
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
            var claim = PipelineRunClaims.For(Request(Guid.NewGuid()), graph, Limits, NullLogger<PipelineRunClaimsTests>.Instance);
            claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
            claims.Add(claimValue!);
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
    public void AGraphWhoseValuesCannotBeRenderedStillGetsItsClaimBecauseNothingItWritesIsRead()
    {
        // FDW-9066: the claim reads the pipeline's cap and its stated key, and nothing the graph writes, so what its uses would render to does not decide it.
        var graph = Graph(3, "Queue");
        graph.Variables.Add(new PipelineVariableConfiguration { Name = "Count", DataType = "Int32", ValueText = "seven" });
        graph.Components.Add(new PipelineComponentConfiguration { Name = "src", ComponentType = "DataSetSource", DataSetName = "{{Count}}", BatchSize = 2 });

        var claim = PipelineRunClaims.For(Request(Guid.NewGuid()), graph, Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
        claimValue.ShouldNotBeNull().Cap.ShouldNotBeNull().Limit.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ADestinationThatDoesNotResolveToOneContainerGetsItsClaim()
    {
        // FDW-9066: the claim does not resolve what a run writes, so a destination that resolves to no recorded container (a table the run itself makes) is not refused.
        var graph = Graph(3, "Queue");
        graph.Components.Add(new PipelineComponentConfiguration { Name = "orders", ComponentType = "ContainerDestination", DataStoreName = "Warehouse", PathName = "dbo", ContainerName = "Orders" });

        var claim = PipelineRunClaims.For(Request(Guid.NewGuid()), graph, Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
        claimValue.ShouldNotBeNull().Cap.ShouldNotBeNull().Limit.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TwoRunsThatWriteOneTableBothStartWhenNeitherTheCapNorAStatedKeyHoldsThem()
    {
        // FDW-9066: what a run writes decides nothing. Two pipelines write the same container; each has room under its own cap, so both runs are in flight at once.
        var claims = new List<PipelineRunClaim>();
        foreach (var name in new[] { "Load orders", "Load orders again" })
        {
            var graph = Graph(3, "Queue");
            graph.Components.Add(new PipelineComponentConfiguration { Name = name, ComponentType = "ContainerDestination", DataStoreName = "Warehouse", PathName = "dbo", ContainerName = "Orders" });
            var claim = PipelineRunClaims.For(Request(Guid.NewGuid()), graph, Limits, NullLogger<PipelineRunClaimsTests>.Instance);
            claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
            claims.Add(claimValue!);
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
    public void APipelineThatQueuesCarriesACapThatDoesNotRefuse()
    {
        var pipelineId = Guid.NewGuid();

        var claim = PipelineRunClaims.For(Request(pipelineId, testRows: 1), Graph(1, "Queue"), Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.ShouldHaveSucceeded().Cap.ShouldBe(new PipelineRunCap($"pipeline/{pipelineId}", 1, false));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AClaimCarriesTheKeyThePipelinesTemplateStatesOverTheRunsParameters()
    {
        var pipeline = new GraphPipelineConfiguration { Name = "Monthly", MaxParallelRuns = 1, OverflowBehavior = "Queue", ClaimKeyTemplate = "chat:{{conversation}}" };

        var claim = PipelineRunClaims.For(Request(Guid.NewGuid(), testRows: 1, new Dictionary<string, object?> { ["conversation"] = "c-9" }), pipeline, Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.ShouldHaveSucceeded().ShouldNotBeNull().StatedKey.ShouldBe("chat:c-9");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(null)]
    [InlineData("{{conversation}}")]
    public void AClaimCarriesNoKeyWhenThePipelineStatesNoneOrTheRunStatesNoTextForItsTemplate(string? template)
    {
        var pipeline = new GraphPipelineConfiguration { Name = "Monthly", MaxParallelRuns = 1, OverflowBehavior = "Queue", ClaimKeyTemplate = template };

        var claim = PipelineRunClaims.For(Request(Guid.NewGuid(), testRows: 1), pipeline, Limits, NullLogger<PipelineRunClaimsTests>.Instance);

        claim.HasSucceeded(out var claimValue).ShouldBeTrue(claim.CurrentMessage);
        claimValue.ShouldNotBeNull().StatedKey.ShouldBeNull();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(0, "Queue", "maxParallelRuns")]
    [InlineData(-2, "Refuse", "maxParallelRuns")]
    [InlineData(1, "", "overflowBehavior")]
    [InlineData(1, "Delay", "overflowBehavior")]
    public void AGraphThatDoesNotStateItsParallelRunsFailsTheRunNamingTheValue(int maxParallelRuns, string overflowBehavior, string value)
    {
        var claim = PipelineRunClaims.For(Request(Guid.NewGuid(), testRows: 1), Graph(maxParallelRuns, overflowBehavior), Limits, NullLogger<PipelineRunClaimsTests>.Instance);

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
            PipelineRunClaims.For(Request(monthly, 1), Graph(1, "Queue"), Limits, NullLogger<PipelineRunClaimsTests>.Instance).ShouldHaveSucceeded(),
            TestContext.Current.CancellationToken);

        var again = scheduler.Enter(
            PipelineRunClaims.For(Request(monthly, 1), Graph(1, "Queue"), Limits, NullLogger<PipelineRunClaimsTests>.Instance).ShouldHaveSucceeded(),
            TestContext.Current.CancellationToken);
        var other = scheduler.Enter(
            PipelineRunClaims.For(Request(Guid.NewGuid(), 1), Graph(1, "Queue"), Limits, NullLogger<PipelineRunClaimsTests>.Instance).ShouldHaveSucceeded(),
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
        var claim = PipelineRunClaims.For(Request(monthly, 1), Graph(2, "Refuse"), Limits, NullLogger<PipelineRunClaimsTests>.Instance).ShouldHaveSucceeded();
        await scheduler.Enter(claim, TestContext.Current.CancellationToken);
        await scheduler.Enter(claim, TestContext.Current.CancellationToken);

        var third = scheduler.Queue(claim);

        third.IsRefused.ShouldBeTrue();
        third.RefusedLimit.ShouldBe(2);
        scheduler.Running.ShouldBe(2);
    }
}
