using Fdw.Services.Abstractions;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Pipelines.TestDouble;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Tests.Runs;

/// <summary>
/// Tests for <see cref="PipelineRuns"/> (FDW-6131, FDW-6244): a start reads the pipeline, takes its pipeline type from the implementation its domain row
/// names (the test double's <see cref="EchoPipelineType"/>, run mode Queued) and hands the run to the runner of that type's run mode; an implementation no
/// pipeline type names and a mode no runner carries out are refused.
/// </summary>
public sealed class PipelineRunsTests
{
    private static readonly Guid PipelineIdentity = Guid.Parse("44444444-0000-0000-0000-000000000004");
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Execution = Guid.Parse("33333333-0000-0000-0000-000000000003");

    private readonly Mock<IPipelineConfigurationProvider> _pipelines = new();
    private readonly Mock<IExecutionRunControl> _runControl = new();
    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<IPipelineRunner> _queued = new();

    public PipelineRunsTests()
    {
        _queued.SetupGet(r => r.RunMode).Returns(PipelineRunModes.ByName("Queued"));
        _queued
            .Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Succeeded(Execution));
    }

    private PipelineRuns Sut(params IPipelineRunner[] runners) =>
        new(_pipelines.Object, runners, _runControl.Object, _tracker.Object, Mock.Of<IAuthenticationContextAccessor>(), NullLogger<PipelineRuns>.Instance);

    private IPipelineImplementationConfiguration Pipeline(string implementation)
    {
        var pipeline = new Mock<IPipelineImplementationConfiguration>();
        pipeline.SetupGet(p => p.Id).Returns(PipelineIdentity);
        pipeline.SetupGet(p => p.Name).Returns("Consolidate");
        pipeline.SetupGet(p => p.Implementation).Returns(implementation);
        _pipelines.Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(pipeline.Object));
        _pipelines.Setup(p => p.Get(It.IsAny<Guid>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(pipeline.Object));
        return pipeline.Object;
    }

    private static PipelineStart Start(Guid? id = null, string? name = "Consolidate", bool awaitCompletion = false) => new()
    {
        PipelineId = id,
        PipelineName = id is null ? name : null,
        TriggerSource = "Pipeline:Orders",
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        Parameters = [],
        AwaitCompletion = awaitCompletion
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartWithRolesCarriesTheContentAsItReadsItAndKeepsAListItAlreadyHas(bool carriesOne)
    {
        var pipeline = Pipeline(EchoPipelineType.OptionName);
        var read = new RunContentEntry(RunContentKinds.Pipeline, PipelineIdentity, "Consolidate", new string('a', 64));
        var carried = read with { Fingerprint = new string('b', 64) };
        var closures = new Mock<IPipelineClosures>();
        closures.Setup(c => c.Of(pipeline, It.IsAny<CancellationToken>())).ReturnsAsync(Result<PipelineClosure>.Succeeded(new PipelineClosure([read], [])));
        PipelineStart? handed = null;
        _queued
            .Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Callback((PipelineStart start, IPipelineImplementationConfiguration _, CancellationToken _) => handed = start)
            .ReturnsAsync(Result<Guid>.Succeeded(Execution));
        var runs = new PipelineRuns(
            _pipelines.Object, [_queued.Object], _runControl.Object, _tracker.Object, Mock.Of<IAuthenticationContextAccessor>(), NullLogger<PipelineRuns>.Instance, closures: closures.Object);

        var result = await runs.Start(Start() with { Content = carriesOne ? [carried] : null }, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        handed.ShouldNotBeNull().Content.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(carriesOne ? carried : read);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineIsHandedToTheRunnerOfItsPipelineTypesRunMode()
    {
        var pipeline = Pipeline(EchoPipelineType.OptionName);
        var start = Start();

        var result = await Sut(_queued.Object).Start(start, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldBe(Execution);
        _queued.Verify(r => r.Start(start, pipeline, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AnImplementationNoPipelineTypeNamesIsRefusedAsPipelineTypeUnknown()
    {
        Pipeline("Telepathic");

        var result = await Sut(_queued.Object).Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-60830");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Telepathic");
        _queued.Verify(
            r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineTypeWhoseRunModeHasNoRunnerInThisHostIsRefusedAsPipelineRunModeUnsupported()
    {
        Pipeline(EchoPipelineType.OptionName);
        var atOnce = new Mock<IPipelineRunner>();
        atOnce.SetupGet(r => r.RunMode).Returns(PipelineRunModes.ByName("AtOnce"));

        var result = await Sut(atOnce.Object).Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-60831");
        atOnce.Verify(
            r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(true, true, "both")]
    [InlineData(false, false, "neither")]
    public async Task AStartThatNamesThePipelineByBothOrNeitherIsRefusedBeforeAnythingIsRead(bool byId, bool byName, string named)
    {
        Pipeline(EchoPipelineType.OptionName);
        var start = new PipelineStart
        {
            PipelineId = byId ? PipelineIdentity : null,
            PipelineName = byName ? "Consolidate" : null,
            TriggerSource = "Pipeline:Orders",
            TenantId = Tenant,
            RunRoles = ["etl-runner"],
            Parameters = [],
            AwaitCompletion = false
        };

        var result = await Sut(_queued.Object).Start(start, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(named);
        _pipelines.Verify(p => p.Get(It.IsAny<Guid>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()), Times.Never);
        _pipelines.Verify(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task APipelineThatIsNotThereIsRefusedNamingIt()
    {
        _pipelines.Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.NoValue());

        var result = await Sut(_queued.Object).Start(Start(name: "Gone"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Gone");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task APipelineWhoseReadFailsIsRefusedWithTheReadsOwnCodeAndNotAsNotFound()
    {
        _pipelines.Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));

        var result = await Sut(_queued.Object).Start(Start(name: "Gone"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        result.CurrentMessage.ShouldBe("the store refused the query");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ARunStartedWithItsCompletionKeptIsAwaitedThroughTheRunnerThatStartedIt()
    {
        Pipeline(EchoPipelineType.OptionName);
        _queued.Setup(r => r.Await(Execution, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var runs = Sut(_queued.Object);

        await runs.Start(Start(awaitCompletion: true), TestContext.Current.CancellationToken);
        var awaited = await runs.Await(Execution, TestContext.Current.CancellationToken);

        awaited.IsSuccess.ShouldBeTrue(awaited.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ARunNotStartedHereToBeAwaitedIsRefused()
    {
        var awaited = await Sut(_queued.Object).Await(Execution, TestContext.Current.CancellationToken);

        awaited.IsFailure.ShouldBeTrue();
        awaited.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-20831");
        _queued.Verify(r => r.Await(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void StopReachesTheRunThroughTheRunControl()
    {
        _runControl.Setup(c => c.Cancel(Execution)).Returns(Result.Succeeded());

        var stopped = Sut(_queued.Object).Stop(Execution, "a person cancelled it");

        stopped.IsSuccess.ShouldBeTrue();
        _runControl.Verify(c => c.Cancel(Execution), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task FollowNamesTheRunsLiveGroupAndItsState()
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Execution);
        item.SetupGet(i => i.State).Returns(ExecutionStateTypes.Running);
        _tracker.Setup(t => t.GetItem(Execution, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));

        var followed = await Sut(_queued.Object).Follow(Execution, TestContext.Current.CancellationToken);

        followed.HasSucceeded(out var followedValue).ShouldBeTrue(followed.CurrentMessage);
        followedValue.ShouldNotBeNull().LiveGroup.ShouldBe("execution:33333333-0000-0000-0000-000000000003");
        followedValue.State.ShouldBe(ExecutionStateTypes.Running.Name);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "FDW8038")]
    public async Task FollowingARunThatIsNotThereSaysItIsNotReadable()
    {
        _tracker.Setup(t => t.GetItem(Execution, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(OperationsLog<PipelineRunsTests>.ExecutionItemNotFound(NullLogger<PipelineRunsTests>.Instance, Execution)));

        var followed = await Sut(_queued.Object).Follow(Execution, TestContext.Current.CancellationToken);

        followed.IsFailure.ShouldBeTrue();
        followed.Messages.ShouldHaveSingleItem().Code.ShouldBe("PIPELINERUNS-30831");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "FDW8038")]
    public async Task FollowingARunThatCannotBeReadAnswersTheReadsFailure()
    {
        _tracker.Setup(t => t.GetItem(Execution, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the database is away")));

        var followed = await Sut(_queued.Object).Follow(Execution, TestContext.Current.CancellationToken);

        followed.IsFailure.ShouldBeTrue();
        followed.Messages.ShouldHaveSingleItem().Message.ShouldBe("the database is away");
    }
}
