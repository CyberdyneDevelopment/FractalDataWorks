using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Transforms;

/// <summary>
/// FDW-9102: the calculation and set limits are read by awaiting the settings provider with the caller's token, each setting once, and a setting that is not positive
/// fails naming it.
/// </summary>
public sealed class CalculationLimitSettingsTests
{
    private static Mock<IEffectiveSettingsProvider> Settings(int value)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        foreach (var name in new[]
        {
            SettingDefinitions.MaxCalculationResults, SettingDefinitions.MaxCalculationNodes, SettingDefinitions.MaxCalculationDepth,
            SettingDefinitions.MaxSetOutputRows, SettingDefinitions.MaxSetLookupRows,
        })
        {
            settings.Setup(s => s.Read<int>(name, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(value)));
        }

        return settings;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheCalculationLimitsAreTheSettingsAsStatedAndEachIsReadWithTheCallersToken()
    {
        var settings = Settings(7);
        using var source = new CancellationTokenSource();

        var read = await CalculationLimitSettings.Read(settings.Object, NullLogger<CalculationLimitSettingsTests>.Instance, source.Token);

        var limits = read.ShouldHaveSucceeded().ShouldNotBeNull();
        limits.MaxResults.ShouldBe(7);
        limits.MaxNodes.ShouldBe(7);
        limits.MaxDepth.ShouldBe(7);
        foreach (var name in new[] { SettingDefinitions.MaxCalculationResults, SettingDefinitions.MaxCalculationNodes, SettingDefinitions.MaxCalculationDepth })
            settings.Verify(s => s.Read<int>(name, null, null, source.Token), Times.Once, name);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheSetLimitsAreTheSettingsAsStatedAndEachIsReadWithTheCallersToken()
    {
        var settings = Settings(9);
        using var source = new CancellationTokenSource();

        var read = await CalculationLimitSettings.ReadSet(settings.Object, NullLogger<CalculationLimitSettingsTests>.Instance, source.Token);

        var limits = read.ShouldHaveSucceeded().ShouldNotBeNull();
        limits.MaxRows.ShouldBe(9);
        limits.MaxLookupRows.ShouldBe(9);
        foreach (var name in new[] { SettingDefinitions.MaxSetOutputRows, SettingDefinitions.MaxSetLookupRows })
            settings.Verify(s => s.Read<int>(name, null, null, source.Token), Times.Once, name);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ASettingThatIsNotPositiveFailsNamingIt(int value)
    {
        var read = await CalculationLimitSettings.Read(Settings(value).Object, NullLogger<CalculationLimitSettingsTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain(SettingDefinitions.MaxCalculationResults);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ASetSettingThatIsNotPositiveFailsNamingIt(int value)
    {
        var read = await CalculationLimitSettings.ReadSet(Settings(value).Object, NullLogger<CalculationLimitSettingsTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain(SettingDefinitions.MaxSetOutputRows);
    }
}
