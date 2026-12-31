using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for the time a stopping host gives its runs (FDW-3786): a setting with no default that must be positive, read for the host, and a
/// shutdown timeout twice as long so the records of the runs it stopped can be closed.
/// </summary>
public sealed class PipelineStopGraceTests
{
    private static IEffectiveSettingsProvider Settings(int seconds)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.PipelineStopGraceSeconds, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(seconds)));
        return settings.Object;
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData(1)]
    [InlineData(60)]
    public async Task APositiveNumberOfSecondsIsTheTimeAndTheShutdownTimeoutIsTwiceIt(int seconds)
    {
        var read = await PipelineStopGrace.Read(Settings(seconds), NullLogger<PipelineStopGrace>.Instance, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.Duration.ShouldBe(TimeSpan.FromSeconds(seconds));
        readValue.ShutdownTimeout.ShouldBe(TimeSpan.FromSeconds(seconds * 2));
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task ANumberThatIsNotPositiveFailsNamingTheSettingAndNoTimeIsAssumed(int seconds)
    {
        var read = await PipelineStopGrace.Read(Settings(seconds), NullLogger<PipelineStopGrace>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("PipelineStopGraceSeconds");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void ATimeThatIsNotPositiveCannotBeBuilt()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => PipelineStopGrace.Of(TimeSpan.Zero));
    }
}
