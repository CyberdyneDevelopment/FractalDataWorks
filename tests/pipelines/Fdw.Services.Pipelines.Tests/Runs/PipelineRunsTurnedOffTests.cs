using Fdw.Services.Abstractions;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Pipelines.TestDouble;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Tests.Runs;

/// <summary>FDW-11088: a pipeline that is turned off is not started, except as a trial run.</summary>
public sealed class PipelineRunsTurnedOffTests
{
    private static readonly Guid PipelineIdentity = Guid.Parse("44444444-0000-0000-0000-000000000004");
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Execution = Guid.Parse("33333333-0000-0000-0000-000000000003");

    private readonly Mock<IPipelineConfigurationProvider> _pipelines = new();
    private readonly Mock<IPipelineRunner> _queued = new();

    public PipelineRunsTurnedOffTests()
    {
        _queued.SetupGet(r => r.RunMode).Returns(PipelineRunModes.ByName("Queued"));
        _queued
            .Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Succeeded(Execution));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineAPersonTurnedOffIsNotStarted()
    {
        Pipeline(enabled: false, disabledByRuleAt: null);

        var result = await Sut().Start(Start(null), TestContext.Current.CancellationToken);

        Refused(result, "a person");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineTheFailureRuleTurnedOffIsNotStarted()
    {
        Pipeline(enabled: false, disabledByRuleAt: DateTimeOffset.UnixEpoch);

        var result = await Sut().Start(Start(null), TestContext.Current.CancellationToken);

        Refused(result, "the failure rule");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(true, null)]
    [InlineData(false, 10)]
    public async Task APipelineThatIsOnOrATrialRunIsStarted(bool enabled, int? testRowsPerSource)
    {
        Pipeline(enabled, disabledByRuleAt: null);

        var result = await Sut().Start(Start(testRowsPerSource), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    private PipelineRuns Sut() => new(
        _pipelines.Object, [_queued.Object], Mock.Of<IExecutionRunControl>(), Mock.Of<IExecutionTracker>(), Mock.Of<IAuthenticationContextAccessor>(),
        NullLogger<PipelineRuns>.Instance);

    private static PipelineStart Start(int? testRowsPerSource) => new()
    {
        PipelineName = "Consolidate",
        TriggerSource = "Schedule:Nightly",
        TenantId = Tenant,
        RunRoles = [],
        Parameters = [],
        AwaitCompletion = false,
        TestRowsPerSource = testRowsPerSource
    };

    private void Refused(Result<Guid> result, string turnedOffBy)
    {
        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-20835");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(turnedOffBy);
        _queued.Verify(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void Pipeline(bool enabled, DateTimeOffset? disabledByRuleAt)
    {
        var pipeline = new Mock<IPipelineImplementationConfiguration>();
        pipeline.SetupGet(p => p.Id).Returns(PipelineIdentity);
        pipeline.SetupGet(p => p.Name).Returns("Consolidate");
        pipeline.SetupGet(p => p.Implementation).Returns(EchoPipelineType.OptionName);
        var switched = pipeline.As<IFailureRuleDisabledPipeline>();
        switched.SetupGet(p => p.IsEnabled).Returns(enabled);
        switched.SetupGet(p => p.DisabledByFailureRuleAt).Returns(disabledByRuleAt);
        _pipelines.Setup(p => p.Get("Consolidate", ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(pipeline.Object));
    }
}
