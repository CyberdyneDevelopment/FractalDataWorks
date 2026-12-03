using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Pipelines.TestDouble;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Tests.Runs;

/// <summary>
/// A start of an abstract pipeline (FDW-8724) is refused by name before a runner is asked, whoever starts it: every start comes through <see cref="PipelineRuns"/>.
/// </summary>
public sealed class PipelineRunsAbstractTests
{
    private readonly Mock<IPipelineConfigurationProvider> _pipelines = new();
    private readonly Mock<IPipelineRunner> _queued = new();
    private readonly Mock<IPipelineImplementationConfiguration> _pipeline = new();

    public PipelineRunsAbstractTests()
    {
        _pipeline.SetupGet(p => p.Id).Returns(Guid.NewGuid());
        _pipeline.SetupGet(p => p.Name).Returns("PlannedFlow");
        _pipelines.Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(_pipeline.Object));
        _queued.SetupGet(r => r.RunMode).Returns(PipelineRunModes.ByName("Queued"));
        _queued
            .Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<Guid>.Success(Guid.NewGuid()));
    }

    private PipelineRuns Sut() => new(
        _pipelines.Object, [_queued.Object], Mock.Of<IExecutionRunControl>(), Mock.Of<IExecutionTracker>(), Mock.Of<IAuthenticationContextAccessor>(),
        NullLogger<PipelineRuns>.Instance);

    private static PipelineStart Start() => new()
    {
        PipelineName = "PlannedFlow",
        TriggerSource = "Api",
        TenantId = Guid.NewGuid(),
        RunRoles = ["etl-runner"],
        Parameters = [],
        AwaitCompletion = false,
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Pipelines.FDW8724")]
    public async Task AStartOfAnAbstractPipelineIsRefusedByNameAndNoRunnerIsAsked()
    {
        _pipeline.SetupGet(p => p.Implementation).Returns(PlannedOnlyPipelineType.OptionName);

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-20833");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("PlannedFlow");
        _queued.Verify(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Pipelines.FDW8724")]
    public async Task AStartOfAPipelineItsTypeDoesNotCallAbstractIsCarriedOut()
    {
        _pipeline.SetupGet(p => p.Implementation).Returns(PersonOnlyPipelineType.OptionName);

        var started = await Sut().Start(Start() with { PersonId = null }, TestContext.Current.CancellationToken);

        started.FirstFailureMessage()?.Code.ShouldNotBe("PIPELINERUNS-20833");
    }
}
