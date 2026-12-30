using Fdw.Services.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Data.Tests.Ownership;

/// <summary>
/// FDW-7990: a platform administrator who is no member of the owning workspace writes an owned path or container by the override, and every use is
/// recorded before the write; anyone else who is no member and may change any workspace is answered by the setting
/// <c>DataStoreOwnerNonMemberWrite</c>. FDW-8015: a read asks the same decision for many items at once. The ownership decision, the writes, the
/// workspace access policy and the authorization service here are the real ones.
/// </summary>
public sealed class DataStoreOwnerOverrideTests
{
    private const string StoreName = "SharedFeeds";
    private const string PathName = "vendor";
    private const string FeedName = "AcmeFeed";
    private const string Override = "datastores:override-owner";
    private const string StoreWrite = "datastores:write";
    private const string AnyWorkspaceWrite = "workspaces:write";
    private static readonly Guid StoreId = Guid.Parse("0193e000-0000-7000-8000-000000000001");
    private static readonly Guid TenantId = Guid.Parse("0193e000-0000-7000-8000-0000000000aa");
    private static readonly Guid PathId = Guid.Parse("0193e000-0000-7000-8000-000000000010");
    private static readonly Guid FeedId = Guid.Parse("0193e000-0000-7000-8000-000000000020");
    private static readonly Guid VendorTeamId = Guid.Parse("0193e000-0000-7000-8000-0000000000f1");
    private static readonly Guid AnalystsId = Guid.Parse("0193e000-0000-7000-8000-0000000000f2");
    private static readonly Guid CallerId = Guid.Parse("0193e000-0000-7000-8000-0000000000c1");

    // The seeded platform administrator: every permission it needs here, the workspace-wide one included.
    private static readonly string[] Administrator = [Override, StoreWrite, AnyWorkspaceWrite];

    // A tenant's administrator or operator acting in their own tenant: may change any workspace there, and is admitted by the owner's rule.
    private static readonly string[] TenantAdministrator = [StoreWrite, AnyWorkspaceWrite];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAdministratorChangesAnOwnedContainerAndItIsRecordedBeforeTheSave()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true);
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var result = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        fixture.Events.ShouldBe(["record", "update"]);
        var entry = fixture.Recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe("DataStoreOwnerOverrideChange");
        entry.ItemKind.ShouldBe(DataContainerItemType.KindName);
        entry.ItemId.ShouldBe(FeedId.ToString("D"));
        entry.Level.Name.ShouldBe("Platform");
        entry.OldValue!.ShouldContain("VendorTeam");
        entry.OldValue!.ShouldContain(StoreName);
        entry.NewValue!.ShouldContain("Json");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerAddedUnderAnOwnedPathIsRecordedAsAdded()
    {
        var fixture = new Fixture(Administrator, ownedPath: true);
        var written = Store();
        var added = new DataContainerConfiguration { Id = Guid.CreateVersion7(), Name = "SecondFeed" };
        written.Paths[0].Containers.Add(added);

        var result = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var entry = fixture.Recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe("DataStoreOwnerOverrideAdd");
        entry.ItemId.ShouldBe(added.Id.ToString("D"));
        entry.OldValue.ShouldBeNull();
        entry.NewValue!.ShouldContain("SecondFeed");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARemovedOwnedContainerIsRecordedAsDeleted()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true);
        var written = Store();
        written.Paths[0].Containers.Clear();

        var result = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var entry = fixture.Recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe("DataStoreOwnerOverrideDelete");
        entry.OldValue!.ShouldContain(FeedName);
        entry.NewValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task DeletingAStoreRecordsEveryOwnedItemOnceInOneRecord()
    {
        var fixture = new Fixture(Administrator, ownedPath: true);

        var result = await fixture.Writes.DeleteStore(StoreId, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        fixture.Events.ShouldBe(["record", "delete"]);
        fixture.Recorded.Select(entry => entry.ItemId).ShouldBe([PathId.ToString("D"), FeedId.ToString("D")]);
        fixture.Recorded.Select(entry => entry.ChangeKind).Distinct(StringComparer.Ordinal).ShouldBe(["DataStoreOwnerOverrideDelete"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAdministratorReleasesAnOwnerAndItIsRecordedBeforeTheRelease()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true);

        var result = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        fixture.Events.ShouldBe(["record", "release"]);
        var entry = fixture.Recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe("DataStoreOwnerOverrideRelease");
        entry.OldValue!.ShouldContain("VendorTeam");
        entry.NewValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAdministratorLendsAContainerOutOfItsPathsOwnerAndItIsRecorded()
    {
        var fixture = new Fixture(Administrator, ownedPath: true);

        var result = await fixture.Ownership.Assign(Feed(), "Analysts", TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        fixture.Events.ShouldBe(["record", "own"]);
        var entry = fixture.Recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe("DataStoreOwnerOverrideAssign");
        entry.OldValue!.ShouldContain("VendorTeam");
        entry.NewValue!.ShouldContain("Analysts");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreAdministratorWithoutTheOverrideIsRefusedAndNothingIsRecorded()
    {
        var fixture = new Fixture([StoreWrite], ownedContainer: true);
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);
        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        saved.IsFailure.ShouldBeTrue();
        released.IsFailure.ShouldBeTrue();
        fixture.Events.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ThePermissionOutsideTheGlobalTenantOverridesNothing()
    {
        // A tenant's administrator holds the override through the shared Admin role; without workspaces:write the owner's rule refuses.
        var fixture = new Fixture([Override, StoreWrite], ownedContainer: true, globalTenant: false);

        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        released.IsFailure.ShouldBeTrue();
        fixture.Events.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberOfTheOwnerIsNotRecordedAsAnOverride()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true, member: true);
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);
        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        released.IsSuccess.ShouldBeTrue(released.CurrentMessage);
        fixture.Events.ShouldBe(["update", "release"]);
        fixture.Recorded.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AWriteOfAnItemNobodyOwnsRecordsNothing()
    {
        var fixture = new Fixture(Administrator);
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        fixture.Events.ShouldBe(["update"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteWhoseRecordCannotBeKeptIsNotMade()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true, recordFails: true);
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);
        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        saved.Messages.Select(message => message.Code).ShouldContain(code => code!.EndsWith("71760", StringComparison.Ordinal));
        released.IsFailure.ShouldBeTrue();
        fixture.Events.ShouldBe(["record", "record"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteThatFailsAfterItsRecordIsMarkedInTheRecord()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true, writeFails: true);
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);

        saved.IsFailure.ShouldBeTrue();
        fixture.Events.ShouldBe(["record", "update", "record"]);
        fixture.Recorded.Select(entry => entry.ChangeKind).ShouldBe(["DataStoreOwnerOverrideChange", "DataStoreOwnerOverrideChangeFailed"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOverrideTheStoresCrossTenantCheckRefusesIsNeitherMadeNorRecorded()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true, crossTenantRefused: true);

        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        released.IsFailure.ShouldBeTrue();
        fixture.Events.ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    // Who asks; whether they are a member; then what they may do about the container's owner: set, release, and whether that is an override.
    [InlineData(new string[0], true, false, true, false)]
    [InlineData(new[] { Override, StoreWrite, AnyWorkspaceWrite }, false, false, true, true)]
    [InlineData(new[] { StoreWrite }, false, false, false, false)]
    [InlineData(new[] { AnyWorkspaceWrite }, false, false, true, false)]
    [InlineData(new string[0], false, false, false, false)]
    public async Task AReadAnswersWhatTheCallerMayDoAboutAnOwnedContainersOwner(
        string[] permissions, bool member, bool maySet, bool mayRelease, bool byOverride)
    {
        var fixture = new Fixture(permissions, ownedContainer: true, member: member);

        var standing = (await fixture.Ownership.Standings([Item()], TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!.ShouldHaveSingleItem();

        standing.Owner!.WorkspaceName.ShouldBe("VendorTeam");
        standing.Owner.OrganizationName.ShouldBe(OwnershipDoubles.Organization);
        (standing.MaySetOwner, standing.MayReleaseOwner, standing.OwnerChangeByOverride).ShouldBe((maySet, mayRelease, byOverride));
        if (byOverride) standing.OwnerChangeRecorded.ShouldBeTrue();
        fixture.Events.ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData(new[] { StoreWrite }, true)]
    [InlineData(new string[0], false)]
    public async Task AReadAnswersAContainerNobodyOwnsByTheStoresRule(string[] permissions, bool maySet)
    {
        var fixture = new Fixture(permissions);

        var standing = (await fixture.Ownership.Standings([Item()], TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!.ShouldHaveSingleItem();

        standing.Owner.ShouldBeNull();
        (standing.MaySetOwner, standing.MayReleaseOwner, standing.OwnerChangeByOverride).ShouldBe((maySet, false, false));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerOwnedThroughItsPathIsSetNotReleased()
    {
        var fixture = new Fixture([], ownedPath: true, member: true);

        var standings = (await fixture.Ownership.Standings(
            [Item(), new DataStoreItemReference(StoreId, PathId, null, new DataStoreItemAddress(StoreName, PathName, null))],
            TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!;

        standings[0].Owner!.ThroughPath.ShouldBeTrue();
        (standings[0].MaySetOwner, standings[0].MayReleaseOwner).ShouldBe((true, false));
        standings[1].Owner!.ThroughPath.ShouldBeFalse();
        (standings[1].MaySetOwner, standings[1].MayReleaseOwner).ShouldBe((false, true));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TwoHundredItemsCostTheSameReadsAsTwo()
    {
        var two = new Fixture(Administrator, ownedPath: true);
        var many = new Fixture(Administrator, ownedPath: true);

        await two.Ownership.Standings([.. Enumerable.Range(0, 2).Select(_ => Under(Guid.CreateVersion7()))], TestContext.Current.CancellationToken);
        var answered = await many.Ownership.Standings([.. Enumerable.Range(0, 200).Select(_ => Under(Guid.CreateVersion7()))], TestContext.Current.CancellationToken);

        answered.ShouldHaveSucceeded()!.Count.ShouldBe(200);
        many.Reads.ShouldBe(two.Reads);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARightsReadThatFailsIsSaidUnderItsOwnCodeAndNeverAnsweredAsMayNot()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true, rolesFail: true);

        var read = await fixture.Ownership.Standings([Item()], TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Code!.Id.ShouldBe(71763);
        read.Messages.First().Message.ShouldContain("could not be decided");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task WithNoSettingANonMembersWriteIsMadeAndRecordedForTheTenant()
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false);
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);
        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        released.IsSuccess.ShouldBeTrue(released.CurrentMessage);
        fixture.Events.ShouldBe(["record", "update", "record", "release"]);
        fixture.Recorded.Select(entry => entry.ChangeKind).ShouldBe(["DataStoreNonMemberWriteChange", "DataStoreNonMemberWriteRelease"]);
        fixture.Recorded.Select(entry => entry.Level.Name).Distinct(StringComparer.Ordinal).ShouldBe(["Tenant"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task UnderRecordANonMemberLendingAContainerOutOfItsPathsOwnerIsRecorded()
    {
        var fixture = new Fixture(TenantAdministrator, ownedPath: true, globalTenant: false, setting: "Record");

        var result = await fixture.Ownership.Assign(Feed(), "Analysts", TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        fixture.Events.ShouldBe(["record", "own"]);
        fixture.Recorded.ShouldHaveSingleItem().ChangeKind.ShouldBe("DataStoreNonMemberWriteAssign");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UnderRecordANonMembersWriteWhoseRecordCannotBeKeptIsNotMade()
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false, setting: "Record", recordFails: true);

        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        released.IsFailure.ShouldBeTrue();
        fixture.Events.ShouldBe(["record"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task UnderAllowANonMembersWriteIsMadeAndNotRecorded()
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false, setting: "Allow");
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);
        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        released.IsSuccess.ShouldBeTrue(released.CurrentMessage);
        fixture.Events.ShouldBe(["update", "release"]);
        fixture.Recorded.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task UnderRefuseANonMembersWriteIsRefusedAndTheRefusalStatesTheSetting()
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false, setting: "Refuse");
        var written = Store();
        written.Paths[0].Containers[0].Format = "Json";

        var saved = await fixture.Writes.UpdateStore(written, TestContext.Current.CancellationToken);
        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        saved.Messages.Select(message => message.Code).ShouldContain(code => code!.EndsWith("101763", StringComparison.Ordinal));
        saved.CurrentMessage!.ShouldContain("DataStoreOwnerNonMemberWrite");
        released.IsFailure.ShouldBeTrue();
        fixture.Events.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task RefuseLeavesThePlatformOverrideAndItsRecordAsTheyAre()
    {
        var fixture = new Fixture(Administrator, ownedContainer: true, setting: "Refuse");

        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        released.IsSuccess.ShouldBeTrue(released.CurrentMessage);
        fixture.Recorded.ShouldHaveSingleItem().ChangeKind.ShouldBe("DataStoreOwnerOverrideRelease");
        fixture.SettingReads.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberIsNeverAnsweredByTheSetting()
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, member: true, globalTenant: false, settingUnreadable: true);

        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        released.IsSuccess.ShouldBeTrue(released.CurrentMessage);
        fixture.SettingReads.ShouldBe(0);
    }

    [Theory]
    [InlineData(true, null, "71765")]
    [InlineData(false, "Sometimes", "91764")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASettingThatCannotBeReadOrIsNoChoiceFailsTheWrite(bool unreadable, string? stated, string code)
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false, setting: stated, settingUnreadable: unreadable);

        var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

        released.Messages.Select(message => message.Code).ShouldContain(found => found!.EndsWith(code, StringComparison.Ordinal));
        fixture.Events.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AHostsOverrideOfTheDeclaredDefaultAppliesWhereNoSettingStatesAValue()
    {
        // The override is process-wide; this class alone reads the default, its tests run one at a time, and the declared value is put back.
        ServiceTypeDefaults.Override(DataStoreOwnerWriteOption.Instance, SettingDefinitions.DataStoreOwnerNonMemberWrite, "Refuse");
        try
        {
            var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false);

            var released = await fixture.Ownership.Release(Feed(), TestContext.Current.CancellationToken);

            released.IsFailure.ShouldBeTrue();
            fixture.Events.ShouldBeEmpty();
        }
        finally
        {
            ServiceTypeDefaults.Override(DataStoreOwnerWriteOption.Instance, SettingDefinitions.DataStoreOwnerNonMemberWrite, "Record");
        }
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("Record", true, true)]
    [InlineData("Allow", true, false)]
    [InlineData("Refuse", false, false)]
    public async Task AReadAnswersANonMemberByTheSettingAsAWriteWould(string setting, bool mayRelease, bool recorded)
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false, setting: setting);

        var standing = (await fixture.Ownership.Standings([Item()], TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!.ShouldHaveSingleItem();

        (standing.MaySetOwner, standing.MayReleaseOwner, standing.OwnerChangeByOverride, standing.OwnerChangeRecorded).ShouldBe((false, mayRelease, false, recorded));
        fixture.Events.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadReadsTheSettingOnceHoweverManyOwningWorkspacesAskIt()
    {
        var fixture = new Fixture(TenantAdministrator, ownedPath: true, ownedContainer: true, containerOfAnalysts: true, globalTenant: false);

        var answered = await fixture.Ownership.Standings(
            [Item(), new DataStoreItemReference(StoreId, PathId, null, new DataStoreItemAddress(StoreName, PathName, null))],
            TestContext.Current.CancellationToken);

        answered.ShouldHaveSucceeded()!.Select(standing => standing.Owner!.WorkspaceName).ShouldBe(["Analysts", "VendorTeam"]);
        fixture.SettingReads.ShouldBe(1);
    }

    [Theory]
    [InlineData(true, null, "71765")]
    [InlineData(false, "Sometimes", "91764")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadWhoseSettingCannotBeUsedIsSaidUnderTheRightsCodeAndNeverAnsweredAsMayNot(bool unreadable, string? stated, string code)
    {
        var fixture = new Fixture(TenantAdministrator, ownedContainer: true, globalTenant: false, setting: stated, settingUnreadable: unreadable);

        var read = await fixture.Ownership.Standings([Item()], TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Code!.Id.ShouldBe(71763);
        read.Messages.Select(message => message.Code).ShouldContain(found => found!.EndsWith(code, StringComparison.Ordinal));
    }

    private static DataStoreItemReference Item() => new(StoreId, PathId, FeedId, Feed());

    private static DataStoreItemReference Under(Guid containerId) => new(StoreId, PathId, containerId, Feed());

    private static DataStoreItemAddress Feed() => new(StoreName, PathName, FeedName);

    // A fresh copy each call, as a read of the store gives: the stored and the written store never share an object.
    private static DataStoreImplementationConfiguration Store() => new()
    {
        Id = StoreId,
        Name = StoreName,
        Domain = "DataStore",
        Implementation = "MsSql",
        WriteMode = "Replace",
        Paths =
        [
            new DataPathConfiguration { Id = PathId, Name = PathName, PathValue = PathName, Containers = [new DataContainerConfiguration { Id = FeedId, Name = FeedName }] },
        ],
    };

    // The caller, the store, the workspaces, the owner rows, the writes and the audit are stand-ins that state their answers and note what happened.
    private sealed class Fixture
    {
        public Fixture(
            IReadOnlyList<string> permissions,
            bool ownedContainer = false,
            bool ownedPath = false,
            bool member = false,
            bool globalTenant = true,
            bool recordFails = false,
            bool writeFails = false,
            bool crossTenantRefused = false,
            bool rolesFail = false,
            string? setting = null,
            bool settingUnreadable = false,
            bool containerOfAnalysts = false)
        {
            WriteFails = writeFails;

            var caller = new Mock<IAuthenticationContext>();
            caller.SetupGet(c => c.UserId).Returns(CallerId.ToString());
            caller.SetupGet(c => c.IsAuthenticated).Returns(true);
            caller.SetupGet(c => c.Roles).Returns([]);
            caller.SetupGet(c => c.Permissions).Returns(permissions);
            caller.SetupGet(c => c.Claims).Returns(globalTenant
                ? new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = "true" }
                : new Dictionary<string, object>(StringComparer.Ordinal));
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupProperty(a => a.Current, caller.Object);

            var membership = new WorkspaceMemberConfiguration
            {
                Id = Guid.CreateVersion7(), Name = $"User:{CallerId}", SubjectType = "User", SubjectId = CallerId, MemberRole = "Contributor", State = "Active",
            };
            var vendorTeam = Workspace(VendorTeamId, "VendorTeam", member ? [membership] : []);
            var analysts = Workspace(AnalystsId, "Analysts", []);

            var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
            stores.Setup(s => s.Get(StoreName, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IDataStoreImplementationConfiguration>.Succeeded(Store()));
            stores.Setup(s => s.TenantOf(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(TenantId));
            stores.Setup(s => s.PermitWrite(StoreId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(crossTenantRefused
                    ? Failure.From(DataStoreItemOwnershipLog<Fixture>.StoreNotFound(NullLogger<Fixture>.Instance, StoreName))
                    : Result.Succeeded());

            stores.Setup(s => s.TenantsOf(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .Callback(() => Reads.Add("tenants"))
                .ReturnsAsync(Result<IReadOnlyDictionary<Guid, Guid>>.Succeeded(new Dictionary<Guid, Guid> { [StoreId] = TenantId }));
            stores.Setup(s => s.PermitWriteOf(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

            var workspaces = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
            workspaces.Setup(w => w.Get(VendorTeamId, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(vendorTeam));
            workspaces.Setup(w => w.Get("Analysts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(analysts));

            workspaces.HoldsWorkspaces(() => Reads.Add("workspaces"), vendorTeam, analysts);

            var owners = new Mock<IWorkspaceResourceOwners>(MockBehavior.Strict);
            owners.Setup(o => o.Owned(DataPathItemType.KindName, TenantId, It.IsAny<CancellationToken>()))
                .Callback(() => Reads.Add("path owners"))
                .ReturnsAsync(Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(
                    ownedPath ? [new WorkspaceResourceOwner(Guid.CreateVersion7(), PathId, VendorTeamId)] : []));
            owners.Setup(o => o.Owned(DataContainerItemType.KindName, TenantId, It.IsAny<CancellationToken>()))
                .Callback(() => Reads.Add("container owners"))
                .ReturnsAsync(Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(ownedContainer ? [new WorkspaceResourceOwner(Guid.CreateVersion7(), FeedId, containerOfAnalysts ? AnalystsId : VendorTeamId)] : []));
            owners.Setup(o => o.Own(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback(() => Events.Add("own"))
                .ReturnsAsync(Result<WorkspaceResourceConfiguration>.Succeeded(new WorkspaceResourceConfiguration { Id = Guid.CreateVersion7(), ResourceId = FeedId }));
            owners.Setup(o => o.Release(It.IsAny<WorkspaceResourceOwner>(), It.IsAny<CancellationToken>()))
                .Callback(() => Events.Add("release"))
                .ReturnsAsync(Result.Succeeded());

            var audit = new Mock<IAdministrativeAudit>(MockBehavior.Strict);
            audit.Setup(a => a.RecordAll(It.IsAny<IReadOnlyList<AdministrativeChangeEntry>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<AdministrativeChangeEntry> entries, CancellationToken _) =>
                {
                    Events.Add("record");
                    if (recordFails)
                        return Failure.From(DataStoreItemOwnershipLog<Fixture>.StoreNotFound(NullLogger<Fixture>.Instance, "audit"));

                    Recorded.AddRange(entries);
                    return Result.Succeeded();
                });

            var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
            roles.Setup(r => r.Get(It.IsAny<int>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
                .Callback(() => Reads.Add("roles"))
                .ReturnsAsync(rolesFail
                    ? Failure.From(DataStoreItemOwnershipLog<Fixture>.StoreNotFound(NullLogger<Fixture>.Instance, "roles"))
                    : Result<IReadOnlyList<IRoleImplementationConfiguration>>.Succeeded([]));
            var policy = new WorkspaceAccessPolicy(accessor.Object, roles.Object, new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict).Object);

            // A setting the platform defines none of is left out of the answer.
            var settings = new Mock<IInheritedSettings>(MockBehavior.Strict);
            settings.Setup(s => s.InForce(
                    It.Is<SettingScope>(scope => scope.TenantId == TenantId),
                    It.Is<IReadOnlyCollection<string>>(names => names.Contains(SettingDefinitions.DataStoreOwnerNonMemberWrite)),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    SettingReads++;
                    Reads.Add("settings");
                    if (settingUnreadable)
                        return Failure.From(DataStoreItemOwnershipLog<Fixture>.StoreNotFound(NullLogger<Fixture>.Instance, "settings"));

                    return Result<IReadOnlyList<EffectiveSetting>>.Succeeded(setting is null
                        ? []
                        : [new EffectiveSetting(SettingDefinitions.DataStoreOwnerNonMemberWrite, "String", null, setting, SettingScope.TenantLevel, null)]);
                });

            Ownership = new DataStoreItemOwnership(
                stores.Object, workspaces.Object, policy, owners.Object, new DefaultAuthorizationService(null), accessor.Object,
                OwnershipDoubles.Organizations(() => Reads.Add("organizations")),
                audit.Object, settings.Object, NullLogger<DataStoreItemOwnership>.Instance);
            Writes = new DataStoreWrites(
                new StoredStore(this), Ownership, new DataStoreRecordedWriteAudit(audit.Object, NullLogger<DataStoreRecordedWriteAudit>.Instance), NullLogger<DataStoreWrites>.Instance);
        }

        public DataStoreItemOwnership Ownership { get; }

        public DataStoreWrites Writes { get; }

        public bool WriteFails { get; }

        public int SettingReads { get; private set; }

        public List<string> Events { get; } = [];

        public List<string> Reads { get; } = [];

        public List<AdministrativeChangeEntry> Recorded { get; } = [];

        private static WorkspaceConfiguration Workspace(Guid id, string name, List<WorkspaceMemberConfiguration> members) => new WorkspaceConfiguration
        {
            Id = id, Name = name, OwnerUserId = Guid.CreateVersion7(), TenantId = TenantId, OrganizationId = Guid.CreateVersion7(),
            Status = "Active", Visibility = "Private", Members = members,
        }.WithDataContents();
    }

    // The provider's unchecked writes: the stored store is read fresh each time, and each write is noted and answers as the fixture states.
    private sealed class StoredStore(Fixture fixture) : IDataStoreUncheckedWrites
    {
        public Task<Result<IDataStoreImplementationConfiguration>> Stored(Guid storeId, CancellationToken cancellationToken) =>
            Task.FromResult(Result<IDataStoreImplementationConfiguration>.Succeeded(Store()));

        public Task<Result> Update(IDataStoreImplementationConfiguration store, CancellationToken cancellationToken) => Written("update");

        public Task<Result> Delete(Guid storeId, CancellationToken cancellationToken) => Written("delete");

        private Task<Result> Written(string what)
        {
            fixture.Events.Add(what);
            return Task.FromResult(fixture.WriteFails
                ? Failure.From(DataStoreItemOwnershipLog<StoredStore>.StoreNotFound(NullLogger<StoredStore>.Instance, StoreName))
                : Result.Succeeded());
        }
    }
}
