using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>FDW-11040: the schedules that hold rights, and their rights taken off.</summary>
[Trait("Category", "Security")]
public sealed class ScheduleRunRightsHoldersTests
{
    private const string Kind = "Cron";

    private static readonly Guid Tenant = Guid.Parse("11040000-0000-0000-0000-0000000000a1");
    private static readonly Guid Granted = Guid.Parse("11040000-0000-0000-0000-000000000001");
    private static readonly Guid Roled = Guid.Parse("11040000-0000-0000-0000-000000000002");
    private static readonly Guid Plain = Guid.Parse("11040000-0000-0000-0000-000000000003");
    private static readonly Guid Grant = Guid.Parse("11040000-0000-0000-0000-0000000000c1");
    private static readonly Guid Pipeline = Guid.Parse("11040000-0000-0000-0000-0000000000b1");

    private readonly List<ScheduleImplementationConfiguration> _saved = [];
    private readonly List<bool> _readsUncached = [];
    private bool _switchedOff;

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADisabledScheduleStillHoldsItsRights()
    {
        _switchedOff = true;

        var holders = await Holders().Holders(TestContext.Current.CancellationToken);

        holders.ShouldHaveSucceeded().ShouldNotBeNull().Select(holder => holder.Id).ShouldBe([Granted, Roled], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task OnlyTheSchedulesWithAGrantOrRunRolesHoldRights()
    {
        var holders = await Holders().Holders(TestContext.Current.CancellationToken);

        var held = holders.ShouldHaveSucceeded().ShouldNotBeNull();
        held.Select(holder => holder.Id).ShouldBe([Granted, Roled], ignoreOrder: true);
        held.ShouldAllBe(holder => string.Equals(holder.Kind, RunRightsHolderKinds.Schedule, StringComparison.Ordinal) && holder.PipelineId == Pipeline);
        held.Single(holder => holder.Id == Granted).RunGrantId.ShouldBe(Grant);
        held.Single(holder => holder.Id == Roled).RunRoles.ShouldBe(["Loader"]);
    }

    // FDW-11244: a schedule another host just made is not in this host's cache yet.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheHoldersAreReadFromTheStoreAndNotFromTheCache()
    {
        var holders = await Holders().Holders(TestContext.Current.CancellationToken);

        holders.IsSuccess.ShouldBeTrue(holders.CurrentMessage);
        _readsUncached.ShouldNotBeEmpty();
        _readsUncached.ShouldAllBe(uncached => uncached);
        UncachedConfigurationReads.IsActive.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task RemovingTheRightsTakesTheRunRolesAndSwitchesTheScheduleOff()
    {
        var removed = await Holders().RemoveRights(
            new RunRightsHolder(RunRightsHolderKinds.Schedule, Roled, Tenant, "roled", Pipeline, null, ["Loader"]), TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        var saved = _saved.ShouldHaveSingleItem();
        saved.Id.ShouldBe(Roled);
        saved.RunRoleNames.ShouldBeEmpty();
        saved.IsEnabled.ShouldBeFalse();
    }

    private ScheduleImplementationConfiguration Stored(Guid id)
    {
        var stored = new ScheduleImplementationConfiguration { Id = id, PipelineId = Pipeline, IsEnabled = !_switchedOff };
        if (id == Granted)
            stored.RunGrantId = Grant;
        if (id == Roled)
            stored.ReplaceRunRoles(["Loader"]);
        return stored;
    }

    // The real provider over three stored schedules; what is saved is recorded.
    private ScheduleRunRightsHolders Holders()
    {
        var rows = TenantRows<DomainConfiguration>.ActingIn(
            Tenant, "Schedule",
            (Row(Granted, "granted"), Tenant), (Row(Roled, "roled"), Tenant), (Row(Plain, "plain"), Tenant));

        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        writer.Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(new Dictionary<Guid, string>()));

        var implementation = new Mock<IConfigurationWriteParticipant<IScheduleImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(ScheduleImplementationConfiguration));
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) => Result<IScheduleImplementationConfiguration>.Succeeded(Stored(id)));
        implementation.Setup(p => p.GetSet(It.IsAny<IEnumerable<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<Guid> ids, int _, CancellationToken _) =>
                Result<IReadOnlyDictionary<Guid, IScheduleImplementationConfiguration>>.Succeeded(
                    ids.ToDictionary(id => id, id => (IScheduleImplementationConfiguration)Stored(id))))
            .Callback(() => _readsUncached.Add(UncachedConfigurationReads.IsActive));
        implementation.Setup(p => p.Save(
                It.IsAny<IScheduleImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((IScheduleImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _)
                => _saved.Add((ScheduleImplementationConfiguration)record))
            .ReturnsAsync(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)));

        var provider = new ScheduleConfigurationProvider(
            NullLogger<ScheduleConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, "Schedule",
            writer.Object, queries.Object);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return new ScheduleRunRightsHolders(provider, new AuthenticationContextAccessor());
    }

    private static DomainConfiguration Row(Guid id, string name) => new() { Id = id, Name = name, Domain = "Schedule", Implementation = Kind };
}
