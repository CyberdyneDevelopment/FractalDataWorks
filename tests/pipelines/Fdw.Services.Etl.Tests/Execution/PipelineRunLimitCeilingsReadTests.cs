using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for <see cref="PipelineRunLimitCeilings.Read{TOwner}(IEffectiveSettingsProvider, Guid, Microsoft.Extensions.Logging.ILogger{TOwner}, CancellationToken)"/> (FDW-6141, slice 2): the ceilings on an Interactive pipeline's time and steps are two settings, read for the run's
/// tenant; a ceiling that is not set to a positive number refuses the run and names the setting, and none is assumed.
/// </summary>
public sealed class PipelineRunLimitCeilingsReadTests
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");

    private static Mock<IEffectiveSettingsProvider> Settings(int runSeconds, int steps)
    {
        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        settings.Setup(s => s.Read<int>(SettingDefinitions.InteractiveMaxRunSecondsCeiling, Tenant, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(runSeconds)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.InteractiveMaxStepsCeiling, Tenant, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(steps)));
        return settings;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task TheCeilingsAreTheTwoSettingsReadForTheRunsTenant()
    {
        var read = await PipelineRunLimitCeilings.Read(Settings(runSeconds: 600, steps: 200).Object, Tenant, NullLogger<PipelineRunLimitCeilingsReadTests>.Instance, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue.ShouldBe(new PipelineRunLimitCeilings(600, 200));
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData(0, 200, nameof(SettingDefinitions.InteractiveMaxRunSecondsCeiling))]
    [InlineData(-1, 200, nameof(SettingDefinitions.InteractiveMaxRunSecondsCeiling))]
    [InlineData(600, 0, nameof(SettingDefinitions.InteractiveMaxStepsCeiling))]
    public async Task ACeilingThatIsNotPositiveRefusesTheRunNamingTheSetting(int runSeconds, int steps, string named)
    {
        var read = await PipelineRunLimitCeilings.Read(Settings(runSeconds, steps).Object, Tenant, NullLogger<PipelineRunLimitCeilingsReadTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.Select(message => message.Code).ShouldContain("PIPELINERUN-20844");
        read.CurrentMessage.ShouldNotBeNull().ShouldContain(named);
    }
}
