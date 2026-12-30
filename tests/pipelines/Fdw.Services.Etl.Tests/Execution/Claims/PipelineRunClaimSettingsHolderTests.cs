using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Etl.Tests.Execution.Claims;

/// <summary>
/// FDW-6939, FDW-9102: a host proves, when it starts, that the four settings of the durable claim are usable, so it stops at start naming the setting and not at the first claim, hours later;
/// the settings are awaited under the system context, read once, and held for the services that claim.
/// </summary>
public sealed class PipelineRunClaimSettingsHolderTests
{
    private static ServiceProvider Host(int lease, int renewal, int poll, int lockMilliseconds, Mock<IAuthenticationContextAccessor>? accessor = null)
    {
        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        settings.Setup(s => s.Read<int>(SettingDefinitions.PipelineRunClaimLeaseSeconds, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(lease)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.PipelineRunClaimRenewalSeconds, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(renewal)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.PipelineRunClaimWaitingPollSeconds, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(poll)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.PipelineRunClaimLockTimeoutMilliseconds, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(lockMilliseconds)));
        var context = accessor ?? new Mock<IAuthenticationContextAccessor>();
        context.SetupProperty(a => a.Current);
        return new ServiceCollection().AddLogging().AddSingleton(settings.Object).AddSingleton(context.Object).BuildServiceProvider();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostThatStatesUsableSettingsHoldsThemUnderTheSystemContext()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        await using var host = Host(60, 20, 5, 30000, accessor);
        var holder = new PipelineRunClaimSettingsHolder(host.GetRequiredService<IServiceScopeFactory>());

        await holder.StartAsync(TestContext.Current.CancellationToken);

        holder.Settings.ShouldBe(new PipelineRunClaimSettings(60, 20, 5, 30000));
        accessor.Object.Current.ShouldBeAssignableTo<SystemAuthenticationContext>();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData(0, 20, 5, 30000, nameof(SettingDefinitions.PipelineRunClaimLeaseSeconds))]
    [InlineData(60, 0, 5, 30000, nameof(SettingDefinitions.PipelineRunClaimRenewalSeconds))]
    [InlineData(60, 20, 0, 30000, nameof(SettingDefinitions.PipelineRunClaimWaitingPollSeconds))]
    [InlineData(60, 20, 5, -1, nameof(SettingDefinitions.PipelineRunClaimLockTimeoutMilliseconds))]
    public async Task AHostThatStatesASettingThatIsNotUsableDoesNotStartNamingIt(int lease, int renewal, int poll, int lockMilliseconds, string named)
    {
        await using var host = Host(lease, renewal, poll, lockMilliseconds);
        var holder = new PipelineRunClaimSettingsHolder(host.GetRequiredService<IServiceScopeFactory>());

        var refused = await Should.ThrowAsync<PipelineStartRefusedException>(async () => await holder.StartAsync(TestContext.Current.CancellationToken));

        refused.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60860");
        refused.Message.ShouldContain(named);
        Should.Throw<InvalidOperationException>(() => holder.Settings);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostWhoseSettingsReadIsCancelledDoesNotStart()
    {
        await using var host = Host(60, 20, 5, 30000);
        Mock.Get(host.GetRequiredService<IEffectiveSettingsProvider>())
            .Setup(s => s.Read<int>(SettingDefinitions.PipelineRunClaimRenewalSeconds, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Result<StatedSetting<int>>)Cancelled.From(new GenericMessage("the read was cancelled")));
        var holder = new PipelineRunClaimSettingsHolder(host.GetRequiredService<IServiceScopeFactory>());

        var refused = await Should.ThrowAsync<PipelineStartRefusedException>(async () => await holder.StartAsync(TestContext.Current.CancellationToken));

        refused.Messages.Select(message => message.Message).ShouldContain("the read was cancelled");
        Should.Throw<InvalidOperationException>(() => holder.Settings);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostThatRegistersNoSettingsServiceDoesNotStartWithTheCodedGap()
    {
        await using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var holder = new PipelineRunClaimSettingsHolder(host.GetRequiredService<IServiceScopeFactory>());

        var refused = await Should.ThrowAsync<PipelineStartRefusedException>(async () => await holder.StartAsync(TestContext.Current.CancellationToken));

        refused.Messages.Select(message => message.Code).ShouldBe(["PIPELINERUNCLAIM-60870"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void AHostThatHasNotStartedHoldsNoNumbersAndAskingForThemIsRefusedNamingWhy()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var holder = new PipelineRunClaimSettingsHolder(host.GetRequiredService<IServiceScopeFactory>());

        var refused = Should.Throw<InvalidOperationException>(() => holder.Settings);

        refused.Message.ShouldContain("before the host has started");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task NumbersThatAreHeldAreNotReadAgain()
    {
        await using var host = Host(60, 20, 5, 30000);
        var holder = new PipelineRunClaimSettingsHolder(host.GetRequiredService<IServiceScopeFactory>());

        await holder.StartAsync(TestContext.Current.CancellationToken);
        await holder.StartAsync(TestContext.Current.CancellationToken);

        Mock.Get(host.GetRequiredService<IEffectiveSettingsProvider>()).Verify(
            s => s.Read<int>(SettingDefinitions.PipelineRunClaimLeaseSeconds, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void TheServicesThatClaimAreMadeBeforeTheHostHasStartedAndAskForTheNumbersOnlyWhenTheyAreUsed()
    {
        // hs876: FastEndpoints builds a route's endpoint, and so its services, while the host maps its routes, which is before the holder has read the settings at start.
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var holder = new PipelineRunClaimSettingsHolder(host.GetRequiredService<IServiceScopeFactory>());
        var gateway = new Mock<IDataGateway>().Object;
        var claims = new Mock<IPipelineRunClaimService>().Object;

        var keyHolds = Should.NotThrow(() => new PipelineKeyHoldService(gateway, "OpsDb", holder, RunReach.System()));
        var claimService = Should.NotThrow(() => new PipelineRunClaimService(gateway, "OpsDb", holder, RunReach.System()));
        var claiming = Should.NotThrow(() => new PipelineRunClaiming(
            new Mock<IPipelineConfigurationProvider>().Object, new Mock<IEffectiveSettingsProvider>().Object, claims, holder,
            new Mock<IHostEnvironment>().Object, new Mock<ISlotRole>().Object, TimeProvider.System));

        keyHolds.ShouldNotBeNull();
        claimService.ShouldNotBeNull();
        claiming.ShouldNotBeNull();
    }
}
