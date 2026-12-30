using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Fdw.Validation.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Tests;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// Tests for the settings that inherit down the platform, tenant and organization tree and can be locked from above (FDW-1579): the
/// nearest value wins, a lock held by a level binds the levels below it, a refused write saves nothing, and a lock is lifted.
/// </summary>
[Trait("Category", "Configuration")]
public sealed class InheritedSettingsTests
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");

    private readonly List<ServerSettingImplementationConfiguration> _server = [];
    private readonly List<TenantSettingImplementationConfiguration> _tenants = [];
    private readonly List<OrganizationSettingImplementationConfiguration> _organizations = [];
    private readonly Mock<IServerSettingConfigurationProvider> _serverProvider = new();
    private readonly Mock<ITenantSettingConfigurationProvider> _tenantProvider = new();
    private readonly Mock<IOrganizationSettingConfigurationProvider> _organizationProvider = new();
    private readonly Mock<IOrganizationScope> _scope = new();
    private readonly Mock<IDescriptionReader> _reader = new();
    private readonly Dictionary<Guid, DescriptionEntry> _texts = [];

    public InheritedSettingsTests()
    {
        _serverProvider.Setup(p => p.Get(It.IsAny<CancellationToken>())).Returns(() =>
            Task.FromResult<Result<IReadOnlyList<IServerSettingImplementationConfiguration>>>(
                Result<IReadOnlyList<IServerSettingImplementationConfiguration>>.Succeeded([.. _server])));
        _tenantProvider.Setup(p => p.Get(It.IsAny<CancellationToken>())).Returns(() =>
            Task.FromResult<Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>>(
                Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Succeeded([.. _tenants])));
        _organizationProvider.Setup(p => p.Get(It.IsAny<CancellationToken>())).Returns(() =>
            Task.FromResult<Result<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>>(
                Result<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>.Succeeded([.. _organizations])));
        _serverProvider.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string name, CancellationToken _) =>
            _server.FirstOrDefault(row => string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase)) is { } held
                ? Result<IServerSettingImplementationConfiguration>.Succeeded(held)
                : Result<IServerSettingImplementationConfiguration>.NoValue());
        // The rows of the names asked for, in one read, composed as the read of one name composes them.
        _serverProvider.AnswersTogether(() => Result<IReadOnlyList<IServerSettingImplementationConfiguration>>.Succeeded([.. _server]));
        // No domain record of any name unless a test says there is one: a member read leaves out a record with no value row, so a setting that has no member is looked up as a record.
        _serverProvider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        _tenantProvider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        _organizationProvider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        _tenantProvider.HoldsRows(() => Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Succeeded([.. _tenants]));
        _organizationProvider.HoldsRows(() => Result<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>.Succeeded([.. _organizations]));
        _serverProvider.Setup(p => p.Save(It.IsAny<IServerSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IServerSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(_server, row))
            .ReturnsAsync(Result.Succeeded());
        _serverProvider.Setup(p => p.Update(It.IsAny<IServerSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IServerSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(_server, row))
            .ReturnsAsync(Result.Succeeded());
        _tenantProvider.Setup(p => p.Save(It.IsAny<ITenantSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((ITenantSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(_tenants, row))
            .ReturnsAsync(Result.Succeeded());
        _tenantProvider.Setup(p => p.Update(It.IsAny<ITenantSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((ITenantSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(_tenants, row))
            .ReturnsAsync(Result.Succeeded());
        _organizationProvider.Setup(p => p.Save(It.IsAny<IOrganizationSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IOrganizationSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(_organizations, row))
            .ReturnsAsync(Result.Succeeded());
        _organizationProvider.Setup(p => p.Update(It.IsAny<IOrganizationSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IOrganizationSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(_organizations, row))
            .ReturnsAsync(Result.Succeeded());
        _scope.Setup(s => s.TenantOf(It.IsAny<string>(), Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        _reader.Setup(r => r.ReadMany(ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IReadOnlyDictionary<Guid, DescriptionEntry>>.Succeeded(_texts));
    }

    // A save stores the row it was given, replacing the one of the same name, as the store would.
    private static void Keep<TRow, TConcrete>(List<TConcrete> rows, TRow row)
        where TRow : class
        where TConcrete : class, TRow
    {
        if (row is TConcrete concrete && !rows.Contains(concrete))
        {
            rows.Add(concrete);
        }
    }

    private InheritedSettings Create()
        => new(_serverProvider.Object, _tenantProvider.Object, _organizationProvider.Object, _scope.Object, _reader.Object, NullLogger<InheritedSettings>.Instance);

    private void Platform(string name, string value, bool locked = false)
        => _server.Add(new ServerSettingImplementationConfiguration { IsActive = true, Name = name, SettingValue = value, DataType = "Int32", IsLocked = locked });

    private void ForTenant(string name, string value, bool locked = false)
        => _tenants.Add(new TenantSettingImplementationConfiguration { IsActive = true, Name = $"{Tenant}/{name}", TenantId = Tenant, SettingName = name, SettingValue = value, IsLocked = locked });

    private void ForOrganization(string name, string value)
        => _organizations.Add(new OrganizationSettingImplementationConfiguration
        {
            IsActive = true,
            Name = $"{Finance}/{name}", TenantId = Tenant, OrganizationId = Finance, SettingName = name, SettingValue = value,
        });

    // FDW-10475: a read of named settings reads their rows only. Every case below proves it answered without a read of a whole list.
    private async Task<Result<EffectiveSetting>> ReadNamed(SettingScope scope)
    {
        var read = await Create().Get(scope, "MaxRows", TestContext.Current.CancellationToken);
        _serverProvider.Verify(p => p.Get(It.IsAny<CancellationToken>()), Times.Never);
        _tenantProvider.Verify(p => p.Get(It.IsAny<CancellationToken>()), Times.Never);
        _organizationProvider.Verify(p => p.Get(It.IsAny<CancellationToken>()), Times.Never);
        return read;
    }

    [Theory]
    [Trait("Category", "Settings.FDW10475")]
    [InlineData(false, false, "500", SettingScope.PlatformLevel, null)]
    [InlineData(true, false, "300", SettingScope.TenantLevel, null)]
    [InlineData(true, true, "300", SettingScope.TenantLevel, SettingScope.TenantLevel)]
    public async Task ATenantReadOfOneSettingReadsNoListOfRows(bool tenantStates, bool tenantLocks, string value, string setAt, string? lockedAt)
    {
        Platform("MaxRows", "500");
        if (tenantStates)
        {
            ForTenant("MaxRows", "300", tenantLocks);
        }

        var read = await ReadNamed(SettingScope.ForTenant(Tenant));

        var setting = read.ShouldHaveSucceeded().ShouldNotBeNull();
        setting.Value.ShouldBe(value);
        setting.SetAt.ShouldBe(setAt);
        setting.LockedAt.ShouldBe(lockedAt);
    }

    [Theory]
    [Trait("Category", "Settings.FDW10475")]
    [InlineData(false, false, "100", SettingScope.OrganizationLevel, null)]
    [InlineData(true, false, "500", SettingScope.PlatformLevel, SettingScope.PlatformLevel)]
    [InlineData(false, true, "300", SettingScope.TenantLevel, SettingScope.TenantLevel)]
    public async Task AnOrganizationReadOfOneSettingReadsNoListOfRows(bool platformLocks, bool tenantLocks, string value, string setAt, string? lockedAt)
    {
        Platform("MaxRows", "500", platformLocks);
        ForTenant("MaxRows", "300", tenantLocks);
        ForOrganization("MaxRows", "100");

        var read = await ReadNamed(SettingScope.ForOrganization(Finance));

        var setting = read.ShouldHaveSucceeded().ShouldNotBeNull();
        setting.Value.ShouldBe(value);
        setting.SetAt.ShouldBe(setAt);
        setting.LockedAt.ShouldBe(lockedAt);
    }

    [Fact]
    [Trait("Category", "Settings.FDW10475")]
    public async Task AnInactiveTenantRowDoesNotCount()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300", locked: true);
        _tenants.Single().IsActive = false;

        var read = await ReadNamed(SettingScope.ForTenant(Tenant));

        var setting = read.ShouldHaveSucceeded().ShouldNotBeNull();
        setting.Value.ShouldBe("500");
        setting.LockedAt.ShouldBeNull();
    }

    [Fact]
    [Trait("Category", "Settings.FDW10475")]
    public async Task ASwitchedOffOrMissingPlatformRowFailsTheRead()
    {
        ForTenant("MaxRows", "300");

        var missing = await ReadNamed(SettingScope.ForTenant(Tenant));
        Platform("MaxRows", "500");
        _server.Single().IsActive = false;
        var switchedOff = await ReadNamed(SettingScope.ForTenant(Tenant));

        missing.IsFailure.ShouldBeTrue();
        switchedOff.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Settings.FDW10475")]
    public async Task AnOrganizationsRecordWithNoValueRowFailsTheReadOfTheSettingForThatOrganization()
    {
        Platform("MaxRows", "500");
        _organizationProvider.Setup(p => p.Get(ServerSettingStore.AskingFor($"{Finance}/MaxRows"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServerSettingStore.Records(new DomainConfiguration { Name = $"{Finance}/MaxRows" }));

        var read = await ReadNamed(SettingScope.ForOrganization(Finance));

        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Settings.FDW10475")]
    public async Task ARowStoredUnderAnotherRecordNameStillCounts()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300");
        _tenants.Single().Name = string.Empty;

        var read = await ReadNamed(SettingScope.ForTenant(Tenant));

        read.ShouldHaveSucceeded()!.Value.ShouldBe("300");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformValueAppliesWhenNoLowerLevelSetsOne()
    {
        Platform("MaxRows", "500");

        var view = await Create().Get(SettingScope.ForTenant(Tenant), "MaxRows", TestContext.Current.CancellationToken);

        view.HasSucceeded(out var viewValue).ShouldBeTrue();
        viewValue!.Value.ShouldBe("500");
        viewValue.SetAt.ShouldBe(SettingScope.PlatformLevel);
        viewValue.IsLocked.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASettingsDescriptionIsReadOnceForTheWholeListAndTheRowsCarryNone()
    {
        var maxRows = new ServerSettingImplementationConfiguration { Id = Guid.NewGuid(), IsActive = true, Name = "MaxRows", SettingValue = "500", DataType = "Int32" };
        var maxDepth = new ServerSettingImplementationConfiguration { Id = Guid.NewGuid(), IsActive = true, Name = "MaxDepth", SettingValue = "8", DataType = "Int32" };
        _server.AddRange([maxRows, maxDepth]);
        _texts[maxRows.Id] = new DescriptionEntry(new DescriptionKey(ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName, maxRows.Id, "en-US"), "MaxRows", null, "The most rows a query reads");

        var listed = await Create().List(SettingScope.ForTenant(Tenant), TestContext.Current.CancellationToken);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue();
        listedValue!.Single(s => s.Name == "MaxRows").Description.ShouldBe("The most rows a query reads");
        listedValue!.Single(s => s.Name == "MaxDepth").Description.ShouldBeNull();
        maxRows.Description.ShouldBeNull();
        _reader.Verify(r => r.ReadMany(ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName,
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(maxRows.Id) && ids.Contains(maxDepth.Id)), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadThatFailsFailsTheAnswerAndNoTextStandsInForIt()
    {
        Platform("MaxRows", "500");
        _reader.Setup(r => r.ReadMany(ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("DescriptionLanguageNotStated")));

        var one = await Create().Get(SettingScope.ForTenant(Tenant), "MaxRows", TestContext.Current.CancellationToken);
        var all = await Create().List(SettingScope.ForTenant(Tenant), TestContext.Current.CancellationToken);

        one.IsFailure.ShouldBeTrue();
        all.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APlatformValueSetForASettingWithNoRowSavesARowThatCarriesNoText()
    {
        var saved = new List<IServerSettingImplementationConfiguration>();
        _serverProvider.Setup(p => p.Save(It.IsAny<IServerSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IServerSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => { saved.Add(row); Keep(_server, row); })
            .ReturnsAsync(Result.Succeeded());

        var set = await Create().Set(SettingScope.ForPlatform(), SettingDefinitions.DescriptionLanguage, "en-US", locked: false, TestContext.Current.CancellationToken);

        set.HasSucceeded(out _).ShouldBeTrue();
        saved.Single().Name.ShouldBe(SettingDefinitions.DescriptionLanguage);
        saved.Single().Description.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task InForceAnswersTheValueThatAppliesLeavesOutAnUndefinedSettingAndReadsNoDescription()
    {
        Platform("MaxRows", "500");
        Platform("MaxDepth", "8", locked: true);
        ForTenant("MaxRows", "300");
        ForTenant("MaxDepth", "4");
        ForTenant("Undefined", "1");

        var inForce = await Create().InForce(SettingScope.ForTenant(Tenant), ["MaxRows", "MaxDepth", "Undefined"], TestContext.Current.CancellationToken);

        inForce.HasSucceeded(out var inForceValue).ShouldBeTrue();
        inForceValue!.Select(setting => (setting.Name, setting.Value)).ShouldBe([("MaxRows", "300"), ("MaxDepth", "8")]);
        _reader.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(100)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task SettingsReadTogetherTakeTheSameReadsHoweverManyTheyAre(int settings)
    {
        string[] names = [.. Enumerable.Range(0, settings).Select(number => $"Setting{number}")];
        foreach (var name in names.Skip(settings / 2))
            Platform(name, "500");

        var inForce = await Create().InForce(SettingScope.ForTenant(Tenant), names, TestContext.Current.CancellationToken);

        inForce.HasSucceeded(out var inForceValue).ShouldBeTrue(inForce.CurrentMessage);
        inForceValue!.Count.ShouldBe(settings - (settings / 2));
        _serverProvider.Invocations.Count(call => call.Method.Name == "Get").ShouldBe(2, "the values of the settings, and the records without one");
        _tenantProvider.Invocations.Count(call => call.Method.Name == "Get").ShouldBeLessThanOrEqualTo(2, "the rows of the tenant, and the records without one");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task InForceFailsWhenATenantReadFailsAndNeverAnswersThePlatformValue()
    {
        Platform("MaxRows", "500");
        _tenantProvider.HoldsRows(Result<IReadOnlyList<ITenantSettingImplementationConfiguration>> () => Failure.From(new GenericMessage("The store is away")));

        var inForce = await Create().InForce(SettingScope.ForTenant(Tenant), ["MaxRows"], TestContext.Current.CancellationToken);

        inForce.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheNearestValueWins()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300");
        ForOrganization("MaxRows", "100");

        var atTenant = await Create().Get(SettingScope.ForTenant(Tenant), "MaxRows", TestContext.Current.CancellationToken);
        var atOrganization = await Create().Get(SettingScope.ForOrganization(Finance), "MaxRows", TestContext.Current.CancellationToken);

        atTenant.ShouldHaveSucceeded()!.Value.ShouldBe("300");
        atTenant.ShouldHaveSucceeded().SetAt.ShouldBe(SettingScope.TenantLevel);
        atOrganization.ShouldHaveSucceeded()!.Value.ShouldBe("100");
        atOrganization.ShouldHaveSucceeded().SetAt.ShouldBe(SettingScope.OrganizationLevel);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APlatformLockMakesThePlatformValueGovernAndIgnoresTheTenantValue()
    {
        Platform("MaxRows", "500", locked: true);
        ForTenant("MaxRows", "300");
        ForOrganization("MaxRows", "100");

        var atOrganization = await Create().Get(SettingScope.ForOrganization(Finance), "MaxRows", TestContext.Current.CancellationToken);

        atOrganization.ShouldHaveSucceeded()!.Value.ShouldBe("500");
        atOrganization.ShouldHaveSucceeded().SetAt.ShouldBe(SettingScope.PlatformLevel);
        atOrganization.ShouldHaveSucceeded().LockedAt.ShouldBe(SettingScope.PlatformLevel);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantLockMakesTheTenantValueGovernTheOrganizations()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300", locked: true);
        ForOrganization("MaxRows", "100");

        var atOrganization = await Create().Get(SettingScope.ForOrganization(Finance), "MaxRows", TestContext.Current.CancellationToken);

        atOrganization.ShouldHaveSucceeded()!.Value.ShouldBe("300");
        atOrganization.ShouldHaveSucceeded().SetAt.ShouldBe(SettingScope.TenantLevel);
        atOrganization.ShouldHaveSucceeded().LockedAt.ShouldBe(SettingScope.TenantLevel);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantCannotSetAValueTheTenantLockedAbove()
    {
        Platform("MaxRows", "500", locked: true);

        var set = await Create().Set(SettingScope.ForTenant(Tenant), "MaxRows", "300", false, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        _tenantProvider.Verify(p => p.Save(It.IsAny<ITenantSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationCannotSetAValueItsTenantLocked()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300", locked: true);

        var set = await Create().Set(SettingScope.ForOrganization(Finance), "MaxRows", "100", false, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        _organizationProvider.Verify(p => p.Save(It.IsAny<IOrganizationSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantLockHoldsAgainstItsOrganizationsOnlyAndNotThePlatform()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300", locked: true);

        var platform = await Create().Set(SettingScope.ForPlatform(), "MaxRows", "400", false, TestContext.Current.CancellationToken);

        platform.HasSucceeded(out _).ShouldBeTrue();
        _server.Single().SettingValue.ShouldBe("400");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantSetsItsValueUnderTheNameTheOlderEndpointsUse()
    {
        Platform("MaxRows", "500");

        var set = await Create().Set(SettingScope.ForTenant(Tenant), "MaxRows", "300", true, TestContext.Current.CancellationToken);

        set.HasSucceeded(out var setValue).ShouldBeTrue();
        setValue!.Value.ShouldBe("300");
        setValue.LockedAt.ShouldBe(SettingScope.TenantLevel);
        var row = _tenants.Single();
        row.Name.ShouldBe($"{Tenant}/MaxRows");
        row.TenantId.ShouldBe(Tenant);
        row.IsLocked.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationSetsItsValueInItsTenantsScope()
    {
        Platform("MaxRows", "500");

        var set = await Create().Set(SettingScope.ForOrganization(Finance), "MaxRows", "100", false, TestContext.Current.CancellationToken);

        set.HasSucceeded(out _).ShouldBeTrue();
        var row = _organizations.Single();
        row.OrganizationId.ShouldBe(Finance);
        row.TenantId.ShouldBe(Tenant);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationCannotLock()
    {
        Platform("MaxRows", "500");

        var set = await Create().Set(SettingScope.ForOrganization(Finance), "MaxRows", "100", true, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        _organizations.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformLiftsATenantsLockAndTheValueStays()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300", locked: true);

        var lifted = await Create().Lift(SettingScope.ForTenant(Tenant), "MaxRows", TestContext.Current.CancellationToken);

        lifted.HasSucceeded(out var liftedValue).ShouldBeTrue();
        liftedValue!.IsLocked.ShouldBeFalse();
        liftedValue.Value.ShouldBe("300");
        _tenants.Single().IsLocked.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task LiftingALockThatIsNotHeldFails()
    {
        Platform("MaxRows", "500");
        ForTenant("MaxRows", "300");

        var lifted = await Create().Lift(SettingScope.ForTenant(Tenant), "MaxRows", TestContext.Current.CancellationToken);

        lifted.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASettingThePlatformDoesNotDefineIsNotFoundBelowThePlatform()
    {
        var set = await Create().Set(SettingScope.ForTenant(Tenant), "Nothing", "1", false, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        _tenants.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationTheCallerMayNotAdministerIsRefusedBeforeAnythingIsRead()
    {
        var other = Guid.NewGuid();
        _scope.Setup(s => s.TenantOf(It.IsAny<string>(), other, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the caller does not act in the organization")));

        var listed = await Create().List(SettingScope.ForOrganization(other), TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeTrue();
        _serverProvider.Verify(p => p.Get(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task TheListHoldsEachActiveSettingWithWhereItIsSet()
    {
        Platform("MaxRows", "500");
        Platform("MaxDepth", "5", locked: true);
        ForTenant("MaxRows", "300");

        var listed = await Create().List(SettingScope.ForTenant(Tenant), TestContext.Current.CancellationToken);

        listed.ShouldHaveSucceeded()!.Count.ShouldBe(2);
        listed.ShouldHaveSucceeded().Single(s => s.Name == "MaxRows").SetAt.ShouldBe(SettingScope.TenantLevel);
        listed.ShouldHaveSucceeded().Single(s => s.Name == "MaxDepth").LockedAt.ShouldBe(SettingScope.PlatformLevel);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheEffectiveProviderStopsAtALockedPlatformValue()
    {
        var tenantRows = new List<ITenantSettingImplementationConfiguration>
        {
            new TenantSettingImplementationConfiguration { IsActive = true, TenantId = Tenant, SettingName = "MaxRows", SettingValue = "300" },
        };
        var server = new Mock<IServerSettingConfigurationProvider>();
        server.Setup(p => p.Get("MaxRows", It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<IServerSettingImplementationConfiguration>.Succeeded(new ServerSettingImplementationConfiguration { IsActive = true, Name = "MaxRows", SettingValue = "500", DataType = "Int32", IsLocked = true }));
        var tenant = new Mock<ITenantSettingConfigurationProvider>();
        tenant.Setup(p => p.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Succeeded(tenantRows));
        var role = new Mock<IRoleSettingConfigurationProvider>();
        var provider = new DefaultEffectiveSettingsProvider(server.Object, tenant.Object, role.Object, NullLogger<DefaultEffectiveSettingsProvider>.Instance);

        var read = await provider.Read<int>("MaxRows", Tenant, cancellationToken: TestContext.Current.CancellationToken);
        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.TryGetValue(out var value).ShouldBeTrue();
        value.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task EachSettingRouteAsksForTheRightItNeedsAtTheOrganizationsScope()
    {
        var other = Guid.NewGuid();
        _scope.Setup(s => s.TenantOf(It.IsAny<string>(), other, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the caller may not administer the organization")));
        var settings = Create();
        var organization = SettingScope.ForOrganization(other);

        await settings.List(organization, TestContext.Current.CancellationToken);
        await settings.Get(organization, "MaxRows", TestContext.Current.CancellationToken);
        await settings.Set(organization, "MaxRows", "1", false, TestContext.Current.CancellationToken);
        await settings.Lift(organization, "MaxRows", TestContext.Current.CancellationToken);

        _scope.Verify(s => s.TenantOf(OrganizationRights.Read, other, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _scope.Verify(s => s.TenantOf(OrganizationRights.Write, other, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASettingWhoseRecordHasNoValueRowFailsEveryReadAndWriteAndIsNeverReadAsNotStated()
    {
        _serverProvider.Setup(p => p.Get(ServerSettingStore.AskingFor("MaxRows"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServerSettingStore.Records(new DomainConfiguration { Name = "MaxRows" }));
        var settings = Create();

        var inForce = await settings.InForce(SettingScope.ForTenant(Tenant), ["MaxRows"], TestContext.Current.CancellationToken);
        var one = await settings.Get(SettingScope.ForTenant(Tenant), "MaxRows", TestContext.Current.CancellationToken);
        var set = await settings.Set(SettingScope.ForPlatform(), "MaxRows", "1", locked: false, TestContext.Current.CancellationToken);

        inForce.IsFailure.ShouldBeTrue();
        one.IsFailure.ShouldBeTrue();
        set.IsFailure.ShouldBeTrue();
        inForce.FailureReason().Code.ShouldNotBeNull().ShouldEndWith("60389");
        _server.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantsRecordWithNoValueRowFailsTheReadOfTheSettingForThatTenant()
    {
        Platform("MaxRows", "500");
        _tenantProvider.Setup(p => p.Get(ServerSettingStore.AskingFor($"{Tenant}/MaxRows"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServerSettingStore.Records(new DomainConfiguration { Name = $"{Tenant}/MaxRows" }));

        var inForce = await Create().InForce(SettingScope.ForTenant(Tenant), ["MaxRows"], TestContext.Current.CancellationToken);

        inForce.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AValueTheSettingsValidationRefusesAnswersBadRequestAndNotAStoreFailure()
    {
        Platform("Documents..PreviewMaxRows", "50");
        _serverProvider.Setup(p => p.Save(It.IsAny<IServerSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IServerSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => ConfigurationValidatorRunner.Validate(row, NullLogger<InheritedSettingsTests>.Instance));

        var set = await Create().Set(SettingScope.ForPlatform(), "Documents..PreviewMaxRows", "60", locked: false, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        set.FailureReason().Code.ShouldBe("INHERITEDSETTING-22902");
        FailureCategory.Of(set).ShouldNotBeNull().HttpStatus.ShouldBe(400);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AWriteTheStoreFailsStillAnswersAStoreFailure()
    {
        Platform("MaxRows", "500");
        _serverProvider.Setup(p => p.Save(It.IsAny<IServerSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("The store is away")));

        var set = await Create().Set(SettingScope.ForPlatform(), "MaxRows", "600", locked: false, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        set.FailureReason().Code.ShouldBe("SETTINGS-72901");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantValueOfADottedSettingNameIsWritten()
    {
        Platform("Documents.PreviewMaxRows", "50");
        _tenantProvider.Setup(p => p.Save(It.IsAny<ITenantSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((ITenantSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(_tenants, row))
            .ReturnsAsync((ITenantSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => ConfigurationValidatorRunner.Validate(row, NullLogger<InheritedSettingsTests>.Instance));

        var set = await Create().Set(SettingScope.ForTenant(Tenant), "Documents.PreviewMaxRows", "20", locked: false, TestContext.Current.CancellationToken);

        var written = set.ShouldHaveSucceeded().ShouldNotBeNull();
        written.Value.ShouldBe("20");
        written.SetAt.ShouldBe(SettingScope.TenantLevel);
    }

}
