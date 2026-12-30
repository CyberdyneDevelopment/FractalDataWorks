using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for <see cref="PipelineRunStarter"/> built over the pipeline layer's run contract (FDW-6131): a run a run starts is handed to
/// <see cref="IPipelineRuns"/> as a start under the starter's execution, and awaited through it.
/// </summary>
public sealed class PipelineRunStarterOverRunsTests
{
    private static readonly Guid Parent = Guid.Parse("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Child = Guid.Parse("33333333-0000-0000-0000-000000000003");

    private readonly Mock<IPipelineRuns> _runs = new();
    private static readonly Guid PipelineId = Guid.Parse("44444444-0000-0000-0000-000000000004");

    private readonly Mock<IPipelineConfigurationProvider> _pipelines = new();
    private readonly FakeRunStartJudgment _judgment = new();

    public PipelineRunStarterOverRunsTests()
    {
        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(new GraphPipelineConfiguration { Id = PipelineId, Name = "Consolidate" }));
    }

    private PipelineRunStarter Sut() => new(_runs.Object, _pipelines.Object, NullLogger<PipelineRunStarter>.Instance, judgment: _judgment);

    private static PipelineRunStart Start() => new()
    {
        ParentExecutionId = Parent,
        PipelineName = "Consolidate",
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        TriggerSource = "Pipeline:Orders",
        Parameters = [],
        AwaitCompletion = false
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartIsJudgedForWhatItReachesWithThePipelineReadBeforeItIsHandedOn()
    {
        _runs.Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Child));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        var judged = _judgment.Judged.ShouldHaveSingleItem();
        judged.Start.RunRoles.ShouldBe(["etl-runner"]);
        judged.Pipeline.Id.ShouldBe(PipelineId);
        _runs.Verify(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartTheJudgmentRefusesIsNotHandedOnAndTheRefusalIsPassedUp()
    {
        _judgment.Answer = Failure.From(new GenericMessage("the roles do not carry datasets:read"));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the roles do not carry datasets:read");
        _runs.Verify(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStarterWithNoJudgmentRefusesEveryStartAndHandsNothingOn()
    {
        var starter = new PipelineRunStarter(_runs.Object, _pipelines.Object, NullLogger<PipelineRunStarter>.Instance);

        var result = await starter.Start(Start(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("registers no judgment");
        _runs.Verify(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AStartIsHandedToTheRunContractUnderTheStartersExecution()
    {
        PipelineStart? handed = null;
        _runs.Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineStart, CancellationToken>((start, _) => handed = start)
            .ReturnsAsync(Result<Guid>.Succeeded(Child));

        var result = await Sut().Start(
            new PipelineRunStart
            {
                ParentExecutionId = Parent,
                PipelineName = "Consolidate",
                TenantId = Tenant,
                RunRoles = ["etl-runner"],
                TriggerSource = "Pipeline:Orders",
                Parameters = [new KeyValuePair<string, string>("Region", "ERCOT")],
                AwaitCompletion = true
            },
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldBe(Child);
        handed.ShouldNotBeNull();
        handed.ParentExecutionId.ShouldBe(Parent);
        handed.PipelineName.ShouldBe("Consolidate");
        handed.PipelineId.ShouldBeNull();
        handed.TenantId.ShouldBe(Tenant);
        handed.TriggerSource.ShouldBe("Pipeline:Orders");
        handed.AwaitCompletion.ShouldBeTrue();
        handed.Opened.ShouldBeNull();
        handed.Parameters.ShouldHaveSingleItem().Value.ShouldBe("ERCOT");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task AwaitAnswersWhatTheRunContractAnswersAndARefusedWaitIsNotASuccess(bool awaitable, bool expected)
    {
        _runs.Setup(r => r.Await(Child, It.IsAny<CancellationToken>())).ReturnsAsync(awaitable
            ? Result.Succeeded()
            : Failure.From(new GenericMessage("not started here")));

        (await Sut().Await(Child, TestContext.Current.CancellationToken)).IsSuccess.ShouldBe(expected);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatWasCancelledIsAwaitedAsCancelledNotAsAFailure()
    {
        // FDW-6065: Await answered a bool, so a cancelled child read as false, the same as a failed one.
        _runs.Setup(r => r.Await(Child, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled.From(new GenericMessage("the run was cancelled")));

        var ended = await Sut().Await(Child, TestContext.Current.CancellationToken);

        ended.IsCancelled.ShouldBeTrue();
        ended.IsFailure.ShouldBeFalse();
    }
}
