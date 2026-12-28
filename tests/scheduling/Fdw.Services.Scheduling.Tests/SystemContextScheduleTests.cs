using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>FDW-10906: under a system context of a tenant, a schedule is read, changed and deleted by name among that tenant's own rows.</summary>
[Trait("Category", "DataIntegrity")]
public sealed class SystemContextScheduleTests
{
    private const string Kind = "Cron";
    private const string Name = "Nightly";

    private static readonly Guid Acme = Guid.Parse("10906000-0000-0000-0000-0000000000a1");
    private static readonly Guid Beta = Guid.Parse("10906000-0000-0000-0000-0000000000b2");
    private static readonly Guid AcmeSchedule = Guid.Parse("10906000-0000-0000-0000-000000000001");
    private static readonly Guid BetaSchedule = Guid.Parse("10906000-0000-0000-0000-000000000002");

    private readonly List<Guid> _saved = [];

    public static TheoryData<Guid, Guid> OwnSchedules => new()
    {
        { Acme, AcmeSchedule },
        { Beta, BetaSchedule },
    };

    public static TheoryData<Guid?, Guid, bool> Writers => new()
    {
        { Beta, Beta, true },
        { PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant, true },
        { null, PlatformTenants.GlobalTenant, true },
        { PlatformTenants.GlobalTenant, Beta, false },
        { Beta, PlatformTenants.DefaultTenant, false },
        { null, Beta, false },
    };

    [Theory]
    [MemberData(nameof(OwnSchedules))]
    [Trait("Priority", "P0")]
    public async Task AReadByANameTwoTenantsHaveFindsTheTenantsOwn(Guid tenant, Guid own)
    {
        var read = await Schedules(HeldByBoth(tenant)).Get(Name, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(own);
    }

    [Theory]
    [MemberData(nameof(OwnSchedules))]
    [Trait("Priority", "P0")]
    public async Task ASaveUnderANameTwoTenantsHaveChangesTheTenantsOwn(Guid tenant, Guid own)
    {
        var rows = HeldByBoth(tenant);

        var saved = await Schedules(rows).Save(new ScheduleImplementationConfiguration(), "Schedule", Kind, Name, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        _saved.ShouldBe([own]);
        rows.Added.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(OwnSchedules))]
    [Trait("Priority", "P0")]
    public async Task AWriteByANameTwoTenantsHaveHoldsTheTenantsOwn(Guid tenant, Guid own)
    {
        var held = await Schedules(HeldByBoth(tenant)).WriteHolding(
            Name, (_, _, _) => Task.FromResult(GenericResult.Success()), TestContext.Current.CancellationToken);

        held.IsSuccess.ShouldBeTrue(held.CurrentMessage);
        held.Value.ShouldBe(own);
    }

    [Theory]
    [MemberData(nameof(OwnSchedules))]
    [Trait("Priority", "P0")]
    public async Task ADeleteByANameTwoTenantsHaveClosesTheTenantsOwn(Guid tenant, Guid own)
    {
        var rows = HeldByBoth(tenant);

        var deleted = await Schedules(rows).Delete(Name, TestContext.Current.CancellationToken);

        deleted.IsSuccess.ShouldBeTrue(deleted.CurrentMessage);
        rows.Closed.ShouldBe([own]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AScheduleOnlyAnotherTenantHasIsNotFound()
    {
        var read = await Schedules(HeldByBeta()).Get(Name, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASaveUnderANameOnlyAnotherTenantHasMakesANewSchedule()
    {
        var rows = HeldByBeta();

        var saved = await Schedules(rows).Save(new ScheduleImplementationConfiguration(), "Schedule", Kind, Name, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        rows.Added.ShouldHaveSingleItem().Name.ShouldBe(Name);
        _saved.ShouldBe([rows.Added[0].Id]);
        _saved.ShouldNotContain(BetaSchedule);
        rows.Closed.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeleteOfANameOnlyAnotherTenantHasClosesNothing()
    {
        var rows = HeldByBeta();

        var deleted = await Schedules(rows).Delete(Name, TestContext.Current.CancellationToken);

        deleted.IsFailure.ShouldBeTrue();
        rows.Closed.ShouldBeEmpty();
    }

    // FDW-10939: which stored schedule a save by name alone may write over.
    [Theory]
    [MemberData(nameof(Writers))]
    [Trait("Priority", "P0")]
    public async Task ASaveByNameAloneWritesOnlyOverTheWritersOwn(Guid? writer, Guid holder, bool written)
    {
        var rows = TenantRows<DomainConfiguration>.ActingIn(writer, "Schedule", (Row(BetaSchedule), holder));

        var saved = await Schedules(rows).Save(new ScheduleImplementationConfiguration(), "Schedule", Kind, Name, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBe(written, saved.CurrentMessage);
        _saved.Count.ShouldBe(written ? 1 : 0);
        _saved.ShouldAllBe(id => id == BetaSchedule);
        rows.Added.ShouldBeEmpty();
        rows.Closed.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASaveWithItsIdWritesAnotherTenantsScheduleFromTheGlobalTenant()
    {
        var rows = TenantRows<DomainConfiguration>.ActingIn(PlatformTenants.GlobalTenant, "Schedule", (Row(BetaSchedule), Beta));

        var saved = await Schedules(rows).Save(
            new ScheduleImplementationConfiguration { Id = BetaSchedule }, "Schedule", Kind, Name, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        _saved.ShouldBe([BetaSchedule]);
    }

    private static TenantRows<DomainConfiguration> HeldByBoth(Guid systemTenant)
        => TenantRows<DomainConfiguration>.UnderASystemContextOf(systemTenant, "Schedule", (Row(AcmeSchedule), Acme), (Row(BetaSchedule), Beta));

    private static TenantRows<DomainConfiguration> HeldByBeta()
        => TenantRows<DomainConfiguration>.UnderASystemContextOf(Acme, "Schedule", (Row(BetaSchedule), Beta));

    private static DomainConfiguration Row(Guid id) => new() { Id = id, Name = Name, Domain = "Schedule", Implementation = Kind };

    private ScheduleConfigurationProvider Schedules(TenantRows<DomainConfiguration> rows)
    {
        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        writer.Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));

        var implementation = new Mock<IConfigurationWriteParticipant<IScheduleImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(ScheduleImplementationConfiguration));
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) => GenericResult<IScheduleImplementationConfiguration>.Success(new ScheduleImplementationConfiguration { Id = id }));
        implementation.Setup(p => p.Save(
                It.IsAny<IScheduleImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((IScheduleImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _) => _saved.Add(record.Id))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));
        implementation.Setup(p => p.Delete(
                It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var provider = new ScheduleConfigurationProvider(
            NullLogger<ScheduleConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, "Schedule", writer.Object, queries.Object);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }
}
