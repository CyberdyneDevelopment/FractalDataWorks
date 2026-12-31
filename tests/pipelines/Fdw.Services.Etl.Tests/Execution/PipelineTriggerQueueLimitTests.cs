using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for how many pipeline triggers the host holds before it starts them (FDW-3155): the number is the setting
/// MaxQueuedPipelineTriggers, and one that is not positive fails, naming it.
/// </summary>
public sealed class PipelineTriggerQueueLimitTests
{
    private static Mock<IEffectiveSettingsProvider> Settings(int capacity)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxQueuedPipelineTriggers, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(capacity)));
        return settings;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheNumberIsTheSettingAsItIsStated()
    {
        var read = await PipelineTriggerQueueLimit.Read(Settings(250).Object, NullLogger<PipelineTriggerQueueLimitTests>.Instance, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue();
        readValue.ShouldBe(250);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task ANumberThatIsNotPositiveFailsNamingTheSetting(int capacity)
    {
        var read = await PipelineTriggerQueueLimit.Read(Settings(capacity).Object, NullLogger<PipelineTriggerQueueLimitTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("MaxQueuedPipelineTriggers");
    }
}
