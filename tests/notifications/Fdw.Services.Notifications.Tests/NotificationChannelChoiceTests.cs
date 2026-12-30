using System;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Results;
using Fdw.Services.Results;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// Tests for <see cref="NotificationChannelChoice"/> (FDW-10864): a name stands for the tenant's own channel, then for the one the platform shares, and never for the channel of
/// another tenant.
/// </summary>
[Trait("Category", "Notifications")]
public sealed class NotificationChannelChoiceTests
{
    private const string Name = "ops-hook";
    private static readonly Guid Tenant = Guid.Parse("0a000000-0000-7000-8000-000000000001");
    private static readonly Guid Another = Guid.Parse("0a000000-0000-7000-8000-000000000002");
    private static readonly DataStoreTarget Rules = new("PlatformConfiguration", "notify", "NotificationRule");

    private readonly NotificationChannelRows _rows = new();

    private Result<Guid> Choose(Guid tenant)
        => NotificationChannelChoice.Choose(_rows.Channels(NotificationChannelChoice.Candidates(Name, tenant)), Name, tenant, NullLogger<NotificationChannelChoiceTests>.Instance);

    [Fact]
    [Trait("Priority", "P0")]
    public void TheTenantsOwnChannelComesBeforeThePlatformsOfTheSameName()
    {
        _rows.Channel(Name, PlatformTenants.GlobalTenant);
        _rows.Channel(Name, Another);
        var own = _rows.Channel(Name, Tenant);

        Choose(Tenant).ShouldHaveSucceeded().ShouldBe(own);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ThePlatformsChannelIsChosenWhenTheTenantHasNone()
    {
        _rows.Channel(Name, Another);
        var shared = _rows.Channel(Name, PlatformTenants.DefaultTenant);

        Choose(Tenant).ShouldHaveSucceeded().ShouldBe(shared);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AChannelOfAnotherTenantIsNeverChosen()
    {
        _rows.Channel(Name, Another);

        Choose(Tenant).Code.ShouldBe(NotificationResultCodes.ByName("ChannelNotInTenant"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ThePlatformChoosesAmongItsOwnChannelsOnly()
    {
        _rows.Channel(Name, Tenant);
        Choose(PlatformTenants.GlobalTenant).Code.ShouldBe(NotificationResultCodes.ByName("ChannelNotInTenant"));

        var shared = _rows.Channel(Name, PlatformTenants.GlobalTenant);
        Choose(PlatformTenants.GlobalTenant).ShouldHaveSucceeded().ShouldBe(shared);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void TwoSharedChannelsOfOneNameAreRefusedAndNoneIsChosen()
    {
        _rows.Channel(Name, PlatformTenants.GlobalTenant);
        _rows.Channel(Name, PlatformTenants.DefaultTenant);

        Choose(Tenant).Code.ShouldBe(ServicesResultCodes.ByName("ConfigurationNameAmbiguous"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheCheckOfASaveGoesByTheTenantOfTheRowThatWasWritten()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        _rows.Holder(mine, Tenant);
        _rows.Holder(theirs, Another);
        _rows.Channel(Name, Tenant);
        await using var unit = await _rows.Unit(TestContext.Current.CancellationToken);

        (await NotificationChannelChoice.Check(unit, Rules, mine, [Name], NullLogger<NotificationChannelChoiceTests>.Instance, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await NotificationChannelChoice.Check(unit, Rules, theirs, [Name], NullLogger<NotificationChannelChoiceTests>.Instance, TestContext.Current.CancellationToken))
            .Code.ShouldBe(NotificationResultCodes.ByName("ChannelNotInTenant"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ARowThatIsNotThereIsAFailureAndNoTenantIsMadeUp()
    {
        _rows.Channel(Name, PlatformTenants.DefaultTenant);
        await using var unit = await _rows.Unit(TestContext.Current.CancellationToken);

        (await NotificationChannelChoice.Check(unit, Rules, Guid.NewGuid(), [Name], NullLogger<NotificationChannelChoiceTests>.Instance, TestContext.Current.CancellationToken))
            .Code.ShouldBe(ServicesResultCodes.ByName("CitedMemberTenantNotStated"));
    }
}
