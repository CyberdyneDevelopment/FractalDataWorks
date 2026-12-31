using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-3692: a new thing is placed in the default workspace of its tenant's default organization with one <c>Owns</c> row, inserted under the
/// workspace's current configuration row inside the unit that makes the thing; every missing piece (no tenant, no user, no default organization,
/// no default workspace, a kind that is not a workspace resource kind) is a refusal that names it and writes nothing.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class DefaultWorkspacePlacementTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Organization = Guid.NewGuid();
    private static readonly Guid DefaultWorkspace = Guid.NewGuid();
    private const string Store = "PlatformConfiguration";

    internal sealed class Accessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }

    internal sealed class Rig
    {
        public Mock<IDataGatewayTransaction> Transaction { get; } = new();

        public Accessor Authentication { get; } = new();


        public List<IDataCommand> Inserts { get; } = [];

        public List<string> ReadContainers { get; } = [];

        public Rig(bool configurationRow = true, bool holdsType = true)
        {
            var caller = new Mock<IAuthenticationContext>();
            caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
            caller.SetupGet(c => c.UserId).Returns(User.ToString("D"));
            Authentication.Current = caller.Object;

            DefaultOrganizations([new DefaultOrganizationRow { Id = Organization, Name = "Default Organization", DefaultWorkspaceId = DefaultWorkspace }]);

            // One row answers both reads of the workspace (FDW-9475): its domain row, whose Implementation states its type and so the table of its configuration row,
            // and that configuration row.
            IEnumerable<Dictionary<string, object?>> parent = configurationRow
                ? [new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = 7, ["Id"] = DefaultWorkspace }]
                : [];
            Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback((IDataCommand command, DataStoreTarget target, CancellationToken token) => ReadContainers.Add(target.Container))
                .ReturnsAsync((IDataCommand _, DataStoreTarget target, CancellationToken _) => Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(
                    string.Equals(target.Container, "WorkspaceItemType", StringComparison.Ordinal)
                        ? holdsType ? [.. DataWorkspaceContents.ItemTypes().Select(type => new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = type.Name })] : []
                        : parent));
            Transaction.Setup(t => t.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback((IDataCommand command, DataStoreTarget target, CancellationToken token) => Inserts.Add(command))
                .ReturnsAsync(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)));

            // A real transaction answers its commit and its rollback; a mock left without them answers null, which the unit reads as a result.
            Transaction.Setup(t => t.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            Transaction.Setup(t => t.Rollback(It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        }

        // What tenant.Organization holds as the tenant's default organization: the placement reads it in the unit, not through a provider.
        public void DefaultOrganizations(IEnumerable<DefaultOrganizationRow> rows) =>
            Transaction.Setup(t => t.Execute<IEnumerable<DefaultOrganizationRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IEnumerable<DefaultOrganizationRow>>.Succeeded(rows));

        public DefaultWorkspacePlacement Placement() =>
            new(Authentication, Store, "workspace", "tenant", NullLogger<DefaultWorkspacePlacement>.Instance);

        // A placement that reads a stated workspace through these two, as a host's scope would give them (FDW-9475).
        public DefaultWorkspacePlacement Placement(IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access)
        {
            var services = new ServiceCollection();
            services.AddSingleton(workspaces);
            services.AddSingleton(access);
            return new(Authentication, services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                Store, "workspace", "tenant", NullLogger<DefaultWorkspacePlacement>.Instance);
        }

        public async Task<ConfigurationWriteScope> Unit()
        {
            var gateway = new Mock<IConfigurationGateway>();
            gateway.SetupGet(g => g.DataStores).Returns([WorkspaceStore()]);
            gateway.Setup(g => g.BeginTransaction(Store, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(Transaction.Object));
            var begun = await ConfigurationWriteScope.Begin(gateway.Object, Store, NullLogger<Rig>.Instance, TestContext.Current.CancellationToken);
            return begun.ShouldHaveSucceeded() ?? throw new InvalidOperationException("the test unit could not be opened");
        }
    }

    // workspace.WorkspaceConfiguration owns workspace.WorkspaceResource through WorkspaceConfigurationRowId, which references its RowId.
    private static IDataStore WorkspaceStore()
    {
        var resource = Container("WorkspaceResource", [], [Key("Physical", "RowId"), Key("Foreign", "WorkspaceConfigurationRowId")]);
        var referenced = new Mock<IDataField>();
        referenced.Setup(f => f.Name).Returns("RowId");
        var owns = new ReferencingKeyBinding(Key("Foreign", "WorkspaceConfigurationRowId", referenced.Object), resource);
        var configuration = Container("WorkspaceConfiguration", [owns], [Key("Physical", "RowId"), Key("Logical", "Id")]);
        var itemType = Container("WorkspaceItemType", [], [Key("Physical", "RowId"), Key("Foreign", "WorkspaceConfigurationRowId")]);
        IReadOnlyList<IDataContainer> containers = [configuration, itemType, resource];

        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Name).Returns("workspace");
        path.Setup(p => p.Containers).Returns(containers);
        path.Setup(p => p.Container(It.IsAny<string>())).Returns((string name) =>
            containers.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal)) is { } found
                ? Result<IDataContainer>.Succeeded(found)
                : Failure.From(new GenericMessage($"No container '{name}'")));
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns(Store);
        store.Setup(s => s.Path(It.IsAny<string>())).Returns(Result<IDataNodePath>.Succeeded(path.Object));
        return store.Object;
    }

    private static IDataContainer Container(string name, IReadOnlyList<ReferencingKeyBinding> referencing, IReadOnlyList<IContainerKey> keys)
    {
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Keys).Returns(keys);
        container.Setup(c => c.ReferencingKeys).Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded(referencing));
        return container.Object;
    }

    private static IContainerKey Key(string keyType, string column, IDataField? referenced = null)
    {
        var local = new Mock<IDataField>();
        local.Setup(f => f.Name).Returns(column);
        var keyField = new Mock<IContainerKeyField>();
        keyField.Setup(k => k.LocalField).Returns(local.Object);
        keyField.Setup(k => k.ReferencedField).Returns(referenced);
        KeyTypeBase type = keyType switch
        {
            "Physical" => new PhysicalKeyType(),
            "Logical" => new LogicalKeyType(),
            "Foreign" => new ForeignKeyType(),
            _ => throw new ArgumentOutOfRangeException(nameof(keyType), keyType, "unsupported key type in test"),
        };
        var key = new Mock<IContainerKey>();
        key.Setup(k => k.KeyType).Returns(type);
        key.Setup(k => k.KeyName).Returns($"{keyType}_{column}");
        key.Setup(k => k.KeyFields).Returns([keyField.Object]);
        return key.Object;
    }

    private static PlacementRequest Request(string kind = "DataSet") => new(kind, Guid.NewGuid(), "NflTeams");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ANewThingGetsAnOwnsRowUnderTheDefaultWorkspacesCurrentConfiguration()
    {
        var rig = new Rig();
        var request = Request();

        var placed = await rig.Placement().Place(request, await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsSuccess.ShouldBeTrue(placed.CurrentMessage);
        var insert = rig.Inserts.ShouldHaveSingleItem().ShouldBeAssignableTo<IConfigurationSaveCommand>();
        var row = insert.InputData.ShouldBeOfType<WorkspaceResourceConfiguration>();
        row.ResourceType.ShouldBe("DataSet");
        row.ResourceId.ShouldBe(request.Id);
        row.Name.ShouldBe("NflTeams");
        row.Relationship.ShouldBe("Owns");
        row.AddedByUserId.ShouldBe(User);
        insert.FieldValues["WorkspaceConfigurationRowId"].ShouldBe(7);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task EveryWorkspaceItemTypeThatCanBeOwnedCanBePlaced()
    {
        var kinds = WorkspaceItemTypes.All().Where(kind => kind.CanBeOwned).Select(kind => kind.Name).ToList();
        kinds.ShouldNotBeEmpty();

        foreach (var kind in kinds)
        {
            var rig = new Rig();

            var placed = await rig.Placement().Place(Request(kind), await rig.Unit(), TestContext.Current.CancellationToken);

            placed.IsSuccess.ShouldBeTrue($"{kind}: {placed.CurrentMessage}");
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AKindThatIsNotAWorkspaceItemTypeIsRefusedAndNothingIsWritten()
    {
        var rig = new Rig();

        var placed = await rig.Placement().Place(Request("Sandwich"), await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Code.ShouldBeOfType<PlacementKindUnknownCode>();
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ACallerActingInNoTenantIsRefusedAndNothingIsWritten()
    {
        var rig = new Rig();
        rig.Authentication.Current = null;

        var placed = await rig.Placement().Place(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Code.ShouldBeOfType<PlacementTenantUnknownCode>();
        ResultCategories.ById(placed.FailureResultCode().ShouldNotBeNull() / 10000).HttpStatus.ShouldBe(403);
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ACallerWhoseIdIsNotAGuidIsRefusedAndNothingIsWritten()
    {
        var rig = new Rig();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        caller.SetupGet(c => c.UserId).Returns("a-service");
        rig.Authentication.Current = caller.Object;

        var placed = await rig.Placement().Place(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Code.ShouldBeOfType<PlacementUserUnknownCode>();
        ResultCategories.ById(placed.FailureResultCode().ShouldNotBeNull() / 10000).HttpStatus.ShouldBe(403);
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ATenantWithNoDefaultOrganizationIsRefusedAndNothingIsWritten()
    {
        var rig = new Rig();
        rig.DefaultOrganizations([]);

        var placed = await rig.Placement().Place(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Code.ShouldBeOfType<DefaultOrganizationMissingCode>();
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AThingOfAnOrganizationThatNamesNoWorkspaceIsRefusedAndNothingIsWritten()
    {
        var rig = new Rig();
        rig.DefaultOrganizations([new DefaultOrganizationRow { Id = Organization, Name = "Default Organization" }]);

        var placed = await rig.Placement().Place(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Code.ShouldBeOfType<DefaultWorkspaceMissingCode>();
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ADefaultWorkspaceWithNoCurrentConfigurationIsRefusedAndNothingIsWritten()
    {
        var rig = new Rig(configurationRow: false);

        var placed = await rig.Placement().Place(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Code.ShouldBeOfType<DefaultWorkspaceMissingCode>();
        rig.Inserts.ShouldBeEmpty();
    }

    // What workspace.WorkspaceResource holds as the current links of one thing: the unplacement reads them in the unit, then retires each.
    private static void Links(Rig rig, params object?[] ids) =>
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(ids.Select(id => new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = id }).ToList()));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ADeletedThingHasEachOfItsCurrentLinksRetiredMarkedDeletedInTheDeletingUnit()
    {
        var rig = new Rig();
        var owning = Guid.NewGuid();
        var attached = Guid.NewGuid();
        Links(rig, owning, attached);

        var unplaced = await rig.Placement().Unplace(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        unplaced.IsSuccess.ShouldBeTrue(unplaced.CurrentMessage);
        var retired = rig.Inserts.Select(command => command.ShouldBeAssignableTo<IConfigurationRetireCommand>()).ToList();
        retired.Count.ShouldBe(2);
        retired.ShouldAllBe(command => command.MarkDeleted);
        retired.Select(command => command.KeyValues.ShouldHaveSingleItem()).ShouldBe([owning, attached], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AThingWithNoLinkIsUnplacedWithNothingWritten()
    {
        var rig = new Rig();
        Links(rig);

        var unplaced = await rig.Placement().Unplace(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        unplaced.IsSuccess.ShouldBeTrue(unplaced.CurrentMessage);
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ACallerInNoTenantStillHasTheLinksOfADeletedThingRetired()
    {
        var rig = new Rig();
        rig.Authentication.Current = null;
        Links(rig, Guid.NewGuid());

        var unplaced = await rig.Placement().Unplace(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        unplaced.IsSuccess.ShouldBeTrue(unplaced.CurrentMessage);
        rig.Inserts.ShouldHaveSingleItem().ShouldBeAssignableTo<IConfigurationRetireCommand>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AKindThatIsNotAWorkspaceItemTypeIsRefusedWhenUnplacedAndNothingIsWritten()
    {
        var rig = new Rig();

        var unplaced = await rig.Placement().Unplace(Request("Sandwich"), await rig.Unit(), TestContext.Current.CancellationToken);

        unplaced.IsFailure.ShouldBeTrue();
        unplaced.Code.ShouldBeOfType<PlacementKindUnknownCode>();
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ALinkThatAnswersNoIdFailsTheUnplacementAndNothingIsWritten()
    {
        var rig = new Rig();
        Links(rig, Guid.NewGuid(), null);

        var unplaced = await rig.Placement().Unplace(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        unplaced.IsFailure.ShouldBeTrue();
        unplaced.CurrentMessage.ShouldNotBeNull().ShouldContain("answered no Id");
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AReadOfTheLinksThatFailsFailsTheUnplacementWithThatFailure()
    {
        var rig = new Rig();
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the links cannot be read")));

        var unplaced = await rig.Placement().Unplace(Request(), await rig.Unit(), TestContext.Current.CancellationToken);

        unplaced.IsFailure.ShouldBeTrue();
        unplaced.CurrentMessage.ShouldBe("the links cannot be read");
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AfterTheDeleteCommitsThePlatformReadsAndRetiresTheLinksTheCallerCouldNotSeeInAUnitOfItsOwn()
    {
        var rig = new Rig();
        var reads = new List<IAuthenticationContext?>();
        var seen = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var answers = new Queue<Guid>([seen, otherTenant]);
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns(() => LinkRows(rig, reads, answers.Dequeue()));
        var unit = await rig.Unit();

        var unplaced = await rig.Placement().Unplace(Request(), unit, TestContext.Current.CancellationToken);
        unplaced.IsSuccess.ShouldBeTrue(unplaced.CurrentMessage);
        rig.Inserts.Select(command => command.ShouldBeAssignableTo<IConfigurationRetireCommand>().KeyValues.ShouldHaveSingleItem()).ShouldBe([seen]);

        var committed = await unit.Commit(TestContext.Current.CancellationToken);

        committed.IsSuccess.ShouldBeTrue(committed.CurrentMessage);
        rig.Inserts.Select(command => command.ShouldBeAssignableTo<IConfigurationRetireCommand>().KeyValues.ShouldHaveSingleItem()).ShouldBe([seen, otherTenant]);
        reads.Count.ShouldBe(2);
        reads[0].ShouldNotBeAssignableTo<SystemAuthenticationContext>();
        reads[1].ShouldBeAssignableTo<SystemAuthenticationContext>();
        rig.Authentication.Current.ShouldNotBeAssignableTo<SystemAuthenticationContext>();
    }

    [Theory]
    [InlineData("DataPath")]
    [InlineData("DataContainer")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AnItemHeldInsideAStoreHasTheLinkOfAnotherTenantsWorkspaceRetiredAfterTheCommitAsAnyKindHas(string kind)
    {
        var rig = new Rig();
        var seen = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var answers = new Queue<Guid>([seen, otherTenant]);
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns(() => LinkRows(rig, [], answers.Dequeue()));
        var unit = await rig.Unit();

        var unplaced = await rig.Placement().Unplace(Request(kind), unit, TestContext.Current.CancellationToken);
        unplaced.IsSuccess.ShouldBeTrue(unplaced.CurrentMessage);
        var committed = await unit.Commit(TestContext.Current.CancellationToken);

        committed.IsSuccess.ShouldBeTrue(committed.CurrentMessage);
        rig.Inserts.Select(command => command.ShouldBeAssignableTo<IConfigurationRetireCommand>().KeyValues.ShouldHaveSingleItem()).ShouldBe([seen, otherTenant]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AFailedPlatformRetireAfterTheCommitAnswersAFailureThatSaysTheDeleteStands()
    {
        var rig = new Rig();
        var answers = new Queue<Result<IEnumerable<Dictionary<string, object?>>>>(
        [
            Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(new List<Dictionary<string, object?>>()),
            Failure.From(new GenericMessage("the links cannot be read")),
        ]);
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult(answers.Dequeue()));
        var unit = await rig.Unit();
        (await rig.Placement().Unplace(Request(), unit, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        var committed = await unit.Commit(TestContext.Current.CancellationToken);

        committed.IsFailure.ShouldBeTrue();
        committed.CurrentMessage.ShouldNotBeNull("a failed commit states why it failed").ShouldContain("deleted");
        rig.Transaction.Verify(t => t.Commit(It.IsAny<CancellationToken>()), Times.Once());
        rig.Transaction.Verify(t => t.Rollback(It.IsAny<CancellationToken>()), Times.Once());
    }

    // The links as one read answers them, noting whose session the read was made under.
    private static Task<Result<IEnumerable<Dictionary<string, object?>>>> LinkRows(Rig rig, List<IAuthenticationContext?> reads, Guid id)
    {
        reads.Add(rig.Authentication.Current);
        return Task.FromResult(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(
            [new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = id }]));
    }

    // What workspace.WorkspaceResource holds as one thing's current Owns links, each under the workspace it states.
    private static void OwningLinks(Rig rig, params (Guid Id, Guid Workspace)[] links) =>
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(
                links.Select(link => new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = link.Id, ["WorkspaceConfigurationId"] = link.Workspace }).ToList()));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ReowningAThingTheWorkspaceAlreadyOwnsBesideAnotherRetiresOnlyTheOtherAndWritesNothingNew()
    {
        var rig = new Rig();
        var kept = Guid.NewGuid();
        var other = Guid.NewGuid();
        OwningLinks(rig, (kept, DefaultWorkspace), (other, Guid.NewGuid()));

        var reowned = await rig.Placement().Reown(Request("DataStore"), DefaultWorkspace, await rig.Unit(), TestContext.Current.CancellationToken);

        // FDW-9475 (scn4): an attach as owned writes the link, then asks this in its unit; the default placement's link is retired, so the thing has one owner.
        reowned.IsSuccess.ShouldBeTrue(reowned.CurrentMessage);
        rig.Inserts.Select(command => command.ShouldBeAssignableTo<IConfigurationRetireCommand>().KeyValues.ShouldHaveSingleItem()).ShouldBe([other]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task ReowningAThingTheWorkspaceAloneOwnsWritesNothing()
    {
        var rig = new Rig();
        OwningLinks(rig, (Guid.NewGuid(), DefaultWorkspace));

        var reowned = await rig.Placement().Reown(Request("DataStore"), DefaultWorkspace, await rig.Unit(), TestContext.Current.CancellationToken);

        reowned.IsSuccess.ShouldBeTrue(reowned.CurrentMessage);
        rig.Inserts.ShouldBeEmpty();
    }

    // FDW-11068: the owning link under the workspace that owned the thing ends; one under another workspace stays.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task DisowningAThingRetiresTheOwningLinkOfThatWorkspaceOnlyAndPlacesItNowhere()
    {
        var rig = new Rig();
        var ended = Guid.NewGuid();
        var former = Guid.NewGuid();
        OwningLinks(rig, (Guid.NewGuid(), DefaultWorkspace), (ended, former));

        var disowned = await rig.Placement().Disown(Request("DataSet"), former, await rig.Unit(), TestContext.Current.CancellationToken);

        disowned.IsSuccess.ShouldBeTrue(disowned.CurrentMessage);
        rig.Inserts.Select(command => command.ShouldBeAssignableTo<IConfigurationRetireCommand>().KeyValues.ShouldHaveSingleItem()).ShouldBe([ended]);
    }

    // An attachment is a link of another relationship: the read asks for the owning links alone, so it is never among those that end.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task DisowningAThingReadsItsOwningLinksOnly()
    {
        var rig = new Rig();
        IDataCommand? read = null;
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => read = command)
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([]));

        var disowned = await rig.Placement().Disown(Request("DataSet"), Guid.NewGuid(), await rig.Unit(), TestContext.Current.CancellationToken);

        disowned.IsSuccess.ShouldBeTrue(disowned.CurrentMessage);
        var filter = read.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        filter.Nodes.OfType<FilterCondition>().Single(condition => string.Equals(condition.PropertyName, "Relationship", StringComparison.Ordinal)).Value.ShouldBe("Owns");
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AReadOfTheLinksThatFailsFailsTheDisownAndNothingIsWritten()
    {
        var rig = new Rig();
        rig.Transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the links cannot be read")));

        var disowned = await rig.Placement().Disown(Request("DataSet"), Guid.NewGuid(), await rig.Unit(), TestContext.Current.CancellationToken);

        disowned.IsFailure.ShouldBeTrue();
        disowned.CurrentMessage.ShouldNotBeNull().ShouldContain("the links cannot be read");
        rig.Inserts.ShouldBeEmpty();
    }

    // FDW-9475: the workspace a create states, read and judged as the caller.
    private static (Mock<IWorkspaceConfigurationProvider> Workspaces, Mock<IWorkspaceAccessPolicy> Access) Stated(IWorkspaceImplementationConfiguration? workspace, Result mayWrite)
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces.Setup(w => w.Get("Team", It.IsAny<CancellationToken>()))
            .ReturnsAsync(workspace is null ? Result<IWorkspaceImplementationConfiguration>.NoValue() : Result<IWorkspaceImplementationConfiguration>.Succeeded(workspace));
        var access = new Mock<IWorkspaceAccessPolicy>();
        access.Setup(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(mayWrite);
        return (workspaces, access);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AStatedWorkspaceGetsTheOwnsRowUnderItsConfigurationRow()
    {
        var rig = new Rig();
        var team = new WorkspaceConfiguration { Id = DefaultWorkspace, Name = "Team" }.WithDataContents();
        var (workspaces, access) = Stated(team, Result.Succeeded());
        var request = Request("DataStore");

        var placement = rig.Placement(workspaces.Object, access.Object);

        // Read and judged before the unit opens (scn4), then written in it with nothing read outside it.
        var resolved = await placement.ResolvePlace(request, "Team", TestContext.Current.CancellationToken);
        resolved.ShouldHaveSucceeded().ShouldBe(DefaultWorkspace);
        rig.Inserts.ShouldBeEmpty();
        var placed = await placement.PlaceIn(request, resolved.ShouldHaveSucceeded(), await rig.Unit(), TestContext.Current.CancellationToken);

        placed.IsSuccess.ShouldBeTrue(placed.CurrentMessage);
        var insert = rig.Inserts.ShouldHaveSingleItem().ShouldBeAssignableTo<IConfigurationSaveCommand>();
        var row = insert.InputData.ShouldBeOfType<WorkspaceResourceConfiguration>();
        row.ResourceType.ShouldBe("DataStore");
        row.ResourceId.ShouldBe(request.Id);
        row.Relationship.ShouldBe("Owns");
        insert.FieldValues["WorkspaceConfigurationRowId"].ShouldBe(7);

        access.Verify(a => a.MayAddItems(team, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AStatedWorkspaceTheCallerMayNotChangeIsRefusedBeforeAnythingIsWritten()
    {
        var rig = new Rig();
        var team = new WorkspaceConfiguration { Id = DefaultWorkspace, Name = "Team" }.WithDataContents();
        var (workspaces, access) = Stated(team, Failure.From(new GenericMessage("may not change Team")));

        var placed = await rig.Placement(workspaces.Object, access.Object).ResolvePlace(Request(), "Team", TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.CurrentMessage.ShouldNotBeNull().ShouldContain("may not change Team");
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AStatedWorkspaceThatIsNotThereIsRefusedAsNotVisibleAndNothingIsWritten()
    {
        var rig = new Rig();
        var (workspaces, access) = Stated(null, Result.Succeeded());

        var placed = await rig.Placement(workspaces.Object, access.Object).ResolvePlace(Request(), "Team", TestContext.Current.CancellationToken);

        // Absent and another tenant's read the same: the caller cannot tell them apart, and nothing falls back to the default workspace.
        placed.IsFailure.ShouldBeTrue();
        placed.Code.ShouldBeOfType<WorkspaceNotVisibleCode>();
        rig.Inserts.ShouldBeEmpty();
        access.Verify(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task APlacementBuiltWithNoScopesRefusesAStatedWorkspaceAndWritesNothing()
    {
        var rig = new Rig();

        var placed = await rig.Placement().ResolvePlace(Request(), "Team", TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        rig.Inserts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task TheMembersOfAWorkspaceTheCallerMayViewAreThoseItLinksToUnderTheirKinds()
    {
        var team = new WorkspaceConfiguration { Id = DefaultWorkspace, Name = "Team" }.WithDataContents();
        var (workspaces, access) = Stated(team, Failure.From(new GenericMessage("may not change Team")));
        access.Setup(a => a.MayViewItems(team, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

        var members = await new Rig().Placement(workspaces.Object, access.Object).InWorkspace(["DataSet", "DataView"], "Team", TestContext.Current.CancellationToken);

        var links = members.ShouldHaveSucceeded().ShouldBeOfType<RelatedRowsFilter>();
        links.TargetContainerName.ShouldBe("WorkspaceResource");
        links.KeyConditions.ShouldBe([("Id", "ResourceId")]);
        var conditions = links.TargetFilter.ShouldBeOfType<FilterGroup>().Nodes.Cast<FilterCondition>().ToDictionary(c => c.PropertyName, StringComparer.Ordinal);
        conditions["WorkspaceConfigurationId"].Value.ShouldBe(DefaultWorkspace);
        conditions["IsCurrent"].Value.ShouldBe(true);
        conditions["IsDeleted"].Value.ShouldBe(false);
        conditions["ResourceType"].Value.ShouldBeAssignableTo<IEnumerable<object?>>().ShouldBe(["DataSet", "DataView"]);
        access.Verify(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task TheMembersOfAWorkspaceTheCallerMayNotViewAreRefused()
    {
        var team = new WorkspaceConfiguration { Id = DefaultWorkspace, Name = "Team" }.WithDataContents();
        var (workspaces, access) = Stated(team, Result.Succeeded());
        access.Setup(a => a.MayViewItems(team, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(new GenericMessage("may not view Team")));

        var members = await new Rig().Placement(workspaces.Object, access.Object).InWorkspace(["DataSet"], "Team", TestContext.Current.CancellationToken);

        members.IsFailure.ShouldBeTrue();
        members.CurrentMessage.ShouldNotBeNull().ShouldContain("may not view Team");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task TheMembersOfAWorkspaceThatIsNotThereAreRefusedAsNotVisible()
    {
        var (workspaces, access) = Stated(null, Result.Succeeded());

        var members = await new Rig().Placement(workspaces.Object, access.Object).InWorkspace(["DataSet"], "Team", TestContext.Current.CancellationToken);

        members.IsFailure.ShouldBeTrue();
        members.Code.ShouldBeOfType<WorkspaceNotVisibleCode>();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task APlacementBuiltWithNoScopesRefusesTheMembersOfAWorkspace()
        => (await new Rig().Placement().InWorkspace(["DataSet"], "Team", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
}
