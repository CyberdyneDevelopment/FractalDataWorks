using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.EtlGateway;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// A run acts with the roles it was started with (FDW-1161). A caller may name only roles they hold, in the tenant they act in,
/// and the roles must reach everything the pipeline reads and writes: every data set, the connection and data store behind each
/// of its sources, every connection it names, and every data store container it touches. A scheduled firing is judged for the
/// same reach without the firing caller holding the roles.
/// </summary>
public sealed class PipelineRunAuthorityTests
{
    private static readonly Guid TenantId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PipelineId = new("33333333-3333-3333-3333-333333333333");
    private static readonly PipelineReach Reach = new("Nightly", [new ReachedDataSet("Orders", false), new ReachedDataSet("OrdersCopy", true)], []) { PipelineId = PipelineId };
    private static readonly PipelineReach StoreReach = new(
        "Nightly", [new ReachedDataSet("OrdersCopy", true)], [new ReachedContainer("Feeds", "orders/v1", "orders", false)]) { PipelineId = PipelineId };
    private static readonly PipelineReach DestinationStoreReach = new(
        "Nightly", [new ReachedDataSet("Orders", false)], [new ReachedContainer("Warehouse", "orders/v1", "orders", true)]) { PipelineId = PipelineId };

    private readonly Mock<IRoleGrants> _grants = new();
    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new();
    private readonly Mock<IConnectionConfigurationProvider> _connections = new();
    private readonly Dictionary<string, Guid> _connectionIds = new(StringComparer.Ordinal);
    private readonly Mock<IDataStoreProvider> _dataStores = new();

    // A container the caller's recorded read does not find is one recorded where the caller cannot see it, in these tests (FDW-7988): the words of the refusal stay those of today.
    private readonly Mock<IUnrecordedContainerJudgment> _unrecorded = new();

    // The owners' judgment of the containers a run writes (FDW-8482) admits them in these tests unless one states otherwise.
    private readonly Mock<IDataStoreRunWrites> _runWrites = new();
    private readonly Mock<ITenantProvider> _tenants = new();

    // The ambient caller the judgment reads as (FDW-8747): the host's view unless the run acts as a person.
    private readonly AuthenticationContextAccessor _accessor = new();

    public PipelineRunAuthorityTests()
    {
        _unrecorded
            .Setup(j => j.Judge(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string store, string path, string container, CancellationToken _) => Result<UnrecordedContainerStanding>.Succeeded(UnrecordedContainerStanding.Refused($"container '{container}' in path '{path}' of data store '{store}' is not visible to the caller")));
        _runWrites
            .Setup(w => w.Admit(
                It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());

        // PipelineRunWriteAdmission's by-name read answers from the record-only setup Visible holds (FDW-10803).
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken ct) =>
                _dataSets.Object.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct));
    }

    // How the data store provider says a store or a container is not there for the caller: a failure in the Missing category (a 3xxxx number).
    private static GenericMessage Missing() => new GenericMessage(MessageSeverity.Error, "not there for this caller", "DATA-31100");

    // A lookup that broke: no category, so it is not an answer about the caller's access.
    private static GenericMessage Broke() => new GenericMessage(MessageSeverity.Error, "the lookup broke");

    private static void ShouldBeTheLookupsOwnFailure(Result result)
    {
        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the lookup broke");
        result.Code.ShouldNotBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
    }

    private PipelineRunAuthority Build() => new(
        _grants.Object, _dataSets.Object, _connections.Object, _dataStores.Object, _unrecorded.Object, NestingThatPasses(), _runWrites.Object, _tenants.Object, _accessor);

    // The nesting check passes: these tests judge no nested data set; GraphDataSetsARunReaches.feature judges the check's own answers (FDW-8269).
    private static IDataSetNestingCheck NestingThatPasses()
    {
        var nesting = new Mock<IDataSetNestingCheck>();
        nesting.Setup(n => n.Check(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        return nesting.Object;
    }

    private static IAuthenticationContext Caller(Guid? tenantId, params string[] roles)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(tenantId);
        caller.SetupGet(c => c.Roles).Returns(roles);
        caller.SetupGet(c => c.UserId).Returns("22222222-2222-2222-2222-222222222222");
        return caller.Object;
    }

    // A person: authenticated and naming a user by a Guid, which is what a run's person is (RunPerson.Of). The loose mock above is not authenticated, so a start by
    // it acts as no person, and is judged as its pipeline's tenant run.
    private static IAuthenticationContext PersonCaller(Guid? tenantId, params string[] roles)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.ActiveTenantId).Returns(tenantId);
        caller.SetupGet(c => c.Roles).Returns(roles);
        caller.SetupGet(c => c.UserId).Returns("22222222-2222-2222-2222-222222222222");
        return caller.Object;
    }

    private void RolesCarry(params string[] permissions)
        => _grants
            .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyCollection<string>>.Succeeded(permissions));

    // A Simple data set: its kind states what a run reads and writes through it (FDW-8269), so it states its kind as a stored record does.
    private static IDataSetImplementationConfiguration DataSetOn(string connection, string? store)
    {
        var dataSet = new Mock<IDataSetImplementationConfiguration>();
        dataSet.SetupGet(d => d.Implementation).Returns("Simple");
        dataSet.SetupGet(d => d.Sources).Returns([new DataSetSourceConfiguration { ConnectionName = connection, DataStoreName = store ?? string.Empty }]);
        return dataSet.Object;
    }

    // Each named data set is visible and sits on the connection "Main" and the data store "Store"; every other name is not visible.
    private void Visible(params string[] dataSets)
    {
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.NoValue());
        foreach (var name in dataSets)
        {
            _dataSets
                .Setup(p => p.Get(name, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(DataSetOn("Main", "Store")));
        }
    }

    // Each named connection is visible by its id, which is how the start reads the connection that serves a data store (FDW-8247); every other id
    // is not visible.
    private void ConnectionsVisible(params string[] names)
    {
        _connections
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IConnectionImplementationConfiguration>.NoValue());
        foreach (var name in names)
        {
            var connection = new Mock<IConnectionImplementationConfiguration>();
            connection.SetupProperty(c => c.Name, name);
            _connections
                .Setup(p => p.Get(ConnectionIdOf(name), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IConnectionImplementationConfiguration>.Succeeded(connection.Object));
        }
    }

    // Every store of these tests is served by the connection "Main".
    private void StoreVisible(string name, bool declaredByHost = false)
    {
        _dataStores
            .Setup(p => p.GetReference(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference(name, ConnectionIdOf("Main"), declaredByHost)));
    }

    // The same id for a connection's name throughout one test.
    private Guid ConnectionIdOf(string name)
    {
        if (!_connectionIds.TryGetValue(name, out var id))
        {
            id = Guid.CreateVersion7();
            _connectionIds[name] = id;
        }

        return id;
    }

    private void ContainerVisible(string store, string path, string container, bool visible)
        => _dataStores
            .Setup(p => p.Get(store, path, container, It.IsAny<CancellationToken>()))
            .ReturnsAsync(visible
                ? Result<IDataContainer>.Succeeded(Mock.Of<IDataContainer>())
                : Failure.From(Missing()));

    // Everything the plain reach touches is visible: both data sets, the connection and the store behind them.
    private void EverythingVisible()
    {
        Visible("Orders", "OrdersCopy");
        ConnectionsVisible("Main");
        StoreVisible("Store");
    }

    // The container the destination reach writes is visible in a store the roles can write (FDW-8482).
    private void WarehouseWritable()
    {
        StoreVisible("Warehouse");
        ContainerVisible("Warehouse", "orders/v1", "orders", visible: true);
    }

    private void RolesCarryAll() => RolesCarry(
        "datasets:read", "datasets:write", "connections:read", "connections:write", "datastores:read", "datastores:write");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunWithNoRoleIsRefused()
    {
        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, [],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task NoRolesAtAllIsRefusedRatherThanReadAsAnEmptyList()
    {
        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, null,
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerActingInNoTenantIsRefused()
    {
        var result = await Build().Authorize(Caller(null, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerCannotStartARunWithARoleTheyDoNotHold()
    {
        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["Admin"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task HeldRolesThatReachEverythingTheCallerCanSeeAreAccepted()
    {
        RolesCarryAll();
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "dataengineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    // FDW-10803: the judgment reads the data set and the connection record-only -- filling no member another domain supplies -- so it costs no
    // description read and needs no DescriptionLanguage. Every visibility test above now runs against that read; the old filling call does not satisfy it.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task TheDataSetAndConnectionAreReadWithoutFilledMembers()
    {
        RolesCarryAll();
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _dataSets.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        _connections.Verify(
            p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
    }

    // FDW-10803: reading the data set record-only does not weaken the permission gate -- a caller who can see the data set but does not carry
    // datasets:read is still refused, after the record is read.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ReadingTheDataSetRecordOnlyStillRefusesACallerWithoutThePermission()
    {
        RolesCarry("connections:read", "connections:write", "datastores:read", "datastores:write");
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataReader"), Reach, ["DataReader"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datasets:read");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task RolesThatCannotWriteTheDestinationAreRefused()
    {
        RolesCarry("datasets:read", "connections:read", "connections:write", "datastores:read", "datastores:write");
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataReader"), Reach, ["DataReader"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datasets:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASourceTheCallerCannotSeeIsRefusedEvenWhenTheRolesCouldReadIt()
    {
        RolesCarryAll();
        Visible("OrdersCopy");
        ConnectionsVisible("Main");
        StoreVisible("Store");

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    // FDW-1161: reading or writing a data set is reading or writing the connection and the data store its sources sit on.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task RolesThatCannotWriteTheConnectionBehindTheDestinationAreRefused()
    {
        RolesCarry("datasets:read", "datasets:write", "connections:read", "datastores:read", "datastores:write");
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("connections:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task RolesThatCannotWriteTheDataStoreBehindTheDestinationAreRefused()
    {
        RolesCarry("datasets:read", "datasets:write", "connections:read", "connections:write", "datastores:read");
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datastores:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataStoreBehindADataSetTheCallerCannotSeeIsRefused()
    {
        RolesCarryAll();
        Visible("Orders", "OrdersCopy");
        ConnectionsVisible("Main");
        _dataStores
            .Setup(p => p.GetReference(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Missing()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    // The data sets the stages and load steps touch are judged like the pipeline's own: a Union or a Lookup reads, a load or a
    // reject step writes.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataSetAStageReadsIsRefusedWhenTheCallerCannotSeeIt()
    {
        RolesCarryAll();
        EverythingVisible();
        var reach = Reach with { DataSets = [.. Reach.DataSets, new ReachedDataSet("OrdersArchive", false)] };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataSetAStageReadsIsAcceptedWhenTheCallerCanSeeItAndTheRolesCanReadIt()
    {
        RolesCarryAll();
        EverythingVisible();
        Visible("Orders", "OrdersCopy", "OrdersArchive");
        var reach = Reach with { DataSets = [.. Reach.DataSets, new ReachedDataSet("OrdersArchive", false)] };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataSetALoadStepWritesNeedsDatasetsWriteEvenWhenThePipelineHasNoDestinationOfItsOwn()
    {
        RolesCarry("datasets:read", "connections:read", "connections:write", "datastores:read", "datastores:write");
        Visible("Orders", "Rejects");
        ConnectionsVisible("Main");
        StoreVisible("Store");
        var reach = new PipelineReach("Nightly", [new ReachedDataSet("Orders", false), new ReachedDataSet("Rejects", true)], []) { PipelineId = PipelineId };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datasets:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerALookupReadsNeedsDatastoresRead()
    {
        RolesCarry("datasets:read", "datasets:write", "connections:read", "connections:write", "datastores:write");
        StoreVisible("Reference");
        ContainerVisible("Reference", "ref/v1", "customers", visible: true);
        var reach = new PipelineReach("Nightly", [], [new ReachedContainer("Reference", "ref/v1", "customers", false)]) { PipelineId = PipelineId };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datastores:read");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerAnExecuteStepWritesNeedsDatastoresWrite()
    {
        RolesCarry("datasets:read", "datasets:write", "connections:read", "connections:write", "datastores:read");
        StoreVisible("Feeds");
        ContainerVisible("Feeds", "orders/v1", "orders", visible: true);
        var reach = new PipelineReach("Nightly", [], [new ReachedContainer("Feeds", "orders/v1", "orders", true)]) { PipelineId = PipelineId };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datastores:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerAnExecuteStepWritesIsAcceptedWhenVisibleAndTheRolesCanWriteTheStore()
    {
        RolesCarryAll();
        EverythingVisible();
        StoreVisible("Feeds");
        ContainerVisible("Feeds", "orders/v1", "orders", visible: true);
        var reach = Reach with { Containers = [new ReachedContainer("Feeds", "orders/v1", "orders", true)] };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AGrantThatSucceedsWithNothingIsAFailureNotAnAcceptance()
    {
        _grants
            .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyCollection<string>>.NoValue());
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AFailedGrantIsAFailure()
    {
        _grants
            .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Mock.Of<IGenericMessage>()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataStoreContainerSourceTheCallerCanSeeAndTheRolesCanReadIsAccepted()
    {
        // connections:read: a container is read through the connection that serves its store, which the start judges (FDW-8269).
        RolesCarry("datastores:read", "datasets:write", "connections:read", "connections:write", "datastores:write");
        EverythingVisible();
        StoreVisible("Feeds");
        ContainerVisible("Feeds", "orders/v1", "orders", visible: true);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreTheHostDeclaresIsNeverAPipelineSource()
    {
        RolesCarryAll();
        EverythingVisible();
        StoreVisible("Feeds", declaredByHost: true);
        ContainerVisible("Feeds", "orders/v1", "orders", visible: true);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerTheCallerCannotSeeIsRefused()
    {
        RolesCarryAll();
        EverythingVisible();
        StoreVisible("Feeds");
        ContainerVisible("Feeds", "orders/v1", "orders", visible: false);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Validation")]
    public async Task AHalfAddressedDataStoreContainerIsRefused()
    {
        RolesCarryAll();
        EverythingVisible();
        var partial = StoreReach with { Containers = [new ReachedContainer("Feeds", string.Empty, "orders", false)] };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), partial, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("data store, path and container together");
    }

    // FDW-1891: a graph reads from and writes to many places, and every one is judged.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task EveryDataSetAGraphReadsIsJudgedNotOnlyTheFirst()
    {
        RolesCarryAll();
        Visible("Orders", "OrdersCopy");
        ConnectionsVisible("Main");
        StoreVisible("Store");
        var reach = Reach with { DataSets = [.. Reach.DataSets, new ReachedDataSet("Customers", false)] };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Customers");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARoleThatCannotReachAnyDataSetTheGraphUsesIsRefusedBeforeTheRun()
    {
        RolesCarry("connections:read");
        Visible("Orders", "OrdersCopy");
        ConnectionsVisible("Main");
        StoreVisible("Store");

        var result = await Build().Authorize(Caller(TenantId, "Nobody"), Reach, ["Nobody"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datasets:read");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataStoreContainerDestinationTheCallerCanSeeAndTheRolesCanWriteIsAccepted()
    {
        RolesCarryAll();
        Visible("Orders");
        ConnectionsVisible("Main");
        StoreVisible("Store");
        StoreVisible("Warehouse");
        ContainerVisible("Warehouse", "orders/v1", "orders", visible: true);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), DestinationStoreReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataStoreContainerDestinationNeedsDatastoresWrite()
    {
        RolesCarry("datasets:read", "datasets:write", "connections:read", "connections:write", "datastores:read");
        Visible("Orders");
        ConnectionsVisible("Main");
        StoreVisible("Store");
        StoreVisible("Warehouse");
        ContainerVisible("Warehouse", "orders/v1", "orders", visible: true);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), DestinationStoreReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datastores:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreTheHostDeclaresIsNeverAPipelineDestination()
    {
        RolesCarryAll();
        Visible("Orders");
        ConnectionsVisible("Main");
        StoreVisible("Store");
        StoreVisible("Warehouse", declaredByHost: true);
        ContainerVisible("Warehouse", "orders/v1", "orders", visible: true);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), DestinationStoreReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    private static readonly PipelineReach PurgeReach = new(
        "Tidy", [], [new ReachedContainer("PlatformConfiguration", "audit", "Entry", true) { Maintains = true }]) { PipelineId = PipelineId };

    // The host declares the store: it has no connection id, and its table is recorded nowhere the caller could read it.
    private void HostStoreDeclared()
    {
        _dataStores
            .Setup(p => p.GetReference("PlatformConfiguration", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference("PlatformConfiguration", null, true)));
        ContainerVisible("PlatformConfiguration", "audit", "Entry", visible: false);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APurgeOfAStoreTheHostDeclaresStartsAndAsksNoOwner()
    {
        RolesCarryAll();
        HostStoreDeclared();

        var result = await Build().Authorize(Caller(AuthConstants.GlobalTenantId, "DataEngineer"), PurgeReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _runWrites.Verify(
            w => w.Admit(It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData("connections:write", "datastores:write")]
    [InlineData("datastores:write", "connections:write")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APurgeOfAStoreTheHostDeclaresRequiresThePermissionsOfAnyOther(string carried, string missing)
    {
        RolesCarry("datastores:read", "connections:read", carried);
        HostStoreDeclared();

        var result = await Build().Authorize(Caller(AuthConstants.GlobalTenantId, "DataEngineer"), PurgeReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(missing);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADestinationInAStoreAPurgeMaintainsIsRefusedWhenTheHostDeclaresIt()
    {
        RolesCarryAll();
        HostStoreDeclared();
        var reach = PurgeReach with
        {
            Containers = [.. PurgeReach.Containers, new ReachedContainer("PlatformConfiguration", "audit", "Entry", true)],
        };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("belongs to the platform");
    }

    // A step that works on the whole store, such as an index rebuild.
    private static readonly PipelineReach RebuildReach = new("Tidy", [], []) { PipelineId = PipelineId, MaintainedStores = ["PlatformConfiguration"] };

    private static PipelineReach MaintenanceReach(bool wholeStore) => wholeStore ? RebuildReach : PurgeReach;

    private void TenantRead(Guid tenantId, bool isGlobal)
    {
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.IsGlobal).Returns(isGlobal);
        _tenants.Setup(t => t.Get(tenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(tenant.Object));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task MaintenanceOfAStoreTheHostDeclaresStartsOnlyInTheGlobalTenant(bool wholeStore, bool person)
    {
        RolesCarryAll();
        HostStoreDeclared();
        TenantRead(TenantId, isGlobal: false);
        TenantRead(AuthConstants.GlobalTenantId, isGlobal: true);
        Func<Guid?, string[], IAuthenticationContext> caller = person ? PersonCaller : Caller;
        var token = TestContext.Current.CancellationToken;

        var tenant = await Build().Authorize(caller(TenantId, ["DataEngineer"]), MaintenanceReach(wholeStore), ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, token);
        var global = await Build().Authorize(
            caller(AuthConstants.GlobalTenantId, ["DataEngineer"]), MaintenanceReach(wholeStore), ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, token);

        tenant.IsFailure.ShouldBeTrue();
        tenant.Code.ShouldBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
        tenant.CurrentMessage.ShouldNotBeNull().ShouldContain(HostStoreMaintenance.Refusal("PlatformConfiguration"));
        global.IsSuccess.ShouldBeTrue(global.CurrentMessage);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledMaintenanceOfAStoreTheHostDeclaresIsJudgedInTheTenantOfTheSchedule(bool wholeStore, bool person)
    {
        RolesCarryAll();
        HostStoreDeclared();
        TenantRead(TenantId, isGlobal: false);
        TenantRead(AuthConstants.GlobalTenantId, isGlobal: true);
        Guid? personId = person ? Guid.CreateVersion7() : null;
        var token = TestContext.Current.CancellationToken;

        var tenant = await Build().AuthorizeScheduled(MaintenanceReach(wholeStore), ["DataEngineer"], TenantId, personId, NullLogger<PipelineRunAuthorityTests>.Instance, token);
        var global = await Build().AuthorizeScheduled(
            MaintenanceReach(wholeStore), ["DataEngineer"], AuthConstants.GlobalTenantId, personId, NullLogger<PipelineRunAuthorityTests>.Instance, token);

        tenant.IsFailure.ShouldBeTrue();
        tenant.CurrentMessage.ShouldNotBeNull().ShouldContain(HostStoreMaintenance.Refusal("PlatformConfiguration"));
        global.IsSuccess.ShouldBeTrue(global.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task MaintenanceOfAWholeStoreTheHostDeclaresRequiresThePermissions()
    {
        RolesCarry("datastores:write");
        HostStoreDeclared();

        var result = await Build().Authorize(Caller(AuthConstants.GlobalTenantId, "DataEngineer"), RebuildReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("connections:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task MaintenanceOfAWholeStoredStoreIsLeftToTheGateway()
    {
        RolesCarry("datastores:read");
        StoreVisible("Warehouse");

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), RebuildReach with { MaintainedStores = ["Warehouse"] }, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMaintainedStoreThatCannotBeReadStopsTheStart()
    {
        RolesCarryAll();
        _dataStores.Setup(p => p.GetReference("PlatformConfiguration", It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(Broke()));

        ShouldBeTheLookupsOwnFailure(await Build().Authorize(Caller(TenantId, "DataEngineer"), RebuildReach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APurgeOfAStoredStoreIsJudgedAtItsOwners()
    {
        RolesCarryAll();
        ConnectionsVisible("Main");
        WarehouseWritable();
        var reach = PurgeReach with { Containers = [new ReachedContainer("Warehouse", "orders/v1", "orders", true) { Maintains = true }] };

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _runWrites.Verify(
            w => w.Admit(It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // A schedule fires with no person behind it: its creator held the roles when it was saved, so the firing caller need not,
    // but the pipeline as it stands now must still be reachable with them.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunIsAcceptedWithoutTheFiringCallerHoldingTheRoles()
    {
        RolesCarryAll();
        EverythingVisible();

        var result = await Build().AuthorizeScheduled(Reach, ["DataEngineer"], TenantId, null,
            NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunWithNoRolesIsRefused()
    {
        var result = await Build().AuthorizeScheduled(Reach, null, TenantId, null, NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunIsRefusedWhenThePipelineNowReachesWhatTheRolesCannotWrite()
    {
        RolesCarry("datasets:read", "connections:read", "datastores:read");
        EverythingVisible();

        var result = await Build().AuthorizeScheduled(Reach, ["DataReader"], TenantId, null,
            NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    // FDW-8482: what the roles reach is judged first; what the run writes is then judged at its owner's scope, as the identity the run acts with.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheOwnersJudgmentIsAskedForTheContainerTheRunWritesAsThePipelinesTenantRun()
    {
        RolesCarryAll();
        EverythingVisible();
        WarehouseWritable();

        var result = await Build().AuthorizeScheduled(DestinationStoreReach, ["DataEngineer"], TenantId, null,
            NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _runWrites.Verify(
            w => w.Admit(
                It.Is<IAuthenticationContext>(runner => runner is TenantRunAuthenticationContext && runner.UserId == PipelineId.ToString("D", CultureInfo.InvariantCulture) && runner.ActiveTenantId == TenantId),
                "Nightly",
                It.Is<IReadOnlyList<DataStoreRunTarget>>(targets => targets.Contains(new DataStoreRunTarget("Warehouse", "orders/v1", "orders"))),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunWithARunAsPersonIsJudgedAsThatPerson()
    {
        var person = new Guid("44444444-4444-4444-4444-444444444444");
        RolesCarryAll();
        EverythingVisible();
        WarehouseWritable();
        var tenant = new Mock<ITenant>();
        _tenants.Setup(t => t.Get(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(tenant.Object));

        var result = await Build().AuthorizeScheduled(DestinationStoreReach, ["DataEngineer"], TenantId, person,
            NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _runWrites.Verify(
            w => w.Admit(
                It.Is<IAuthenticationContext>(runner => runner.UserId == person.ToString() && runner.Roles.Contains("DataEngineer")),
                "Nightly", It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARefusalOfTheOwnersJudgmentIsTheStartsOwnAnswer()
    {
        RolesCarryAll();
        EverythingVisible();
        WarehouseWritable();
        _runWrites
            .Setup(w => w.Admit(
                It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Broke()));

        var result = await Build().AuthorizeScheduled(DestinationStoreReach, ["DataEngineer"], TenantId, null,
            NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheLookupsOwnFailure(result);
    }

    // FDW-3630: a lookup answers three ways, and only two of them are the caller's access. A lookup that broke is its own failure with its own messages, not a refusal of the run.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataSetLookupThatBrokeIsItsOwnFailureAndNotARefusal()
    {
        RolesCarryAll();
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheLookupsOwnFailure(result);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AConnectionLookupThatBrokeIsItsOwnFailureAndNotARefusal()
    {
        RolesCarryAll();
        Visible("Orders", "OrdersCopy");
        StoreVisible("Store");
        _connections
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheLookupsOwnFailure(result);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataStoreLookupThatBrokeIsItsOwnFailureAndNotARefusal()
    {
        RolesCarryAll();
        Visible("Orders", "OrdersCopy");
        ConnectionsVisible("Main");
        _dataStores
            .Setup(p => p.GetReference(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheLookupsOwnFailure(result);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerStoreLookupThatBrokeIsItsOwnFailureAndNotARefusal()
    {
        RolesCarryAll();
        EverythingVisible();
        _dataStores
            .Setup(p => p.GetReference("Feeds", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheLookupsOwnFailure(result);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AContainerLookupThatBrokeIsItsOwnFailureAndNotARefusal()
    {
        RolesCarryAll();
        EverythingVisible();
        StoreVisible("Feeds");
        _dataStores
            .Setup(p => p.Get("Feeds", "orders/v1", "orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheLookupsOwnFailure(result);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnythingTheLookupSaysIsNotThereIsARefusalOfTheRun()
    {
        RolesCarryAll();
        Visible("OrdersCopy");
        ConnectionsVisible("Main");
        StoreVisible("Store");

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreOrContainerTheProviderSaysIsMissingIsARefusalOfTheRun()
    {
        RolesCarryAll();
        EverythingVisible();
        StoreVisible("Feeds");
        ContainerVisible("Feeds", "orders/v1", "orders", visible: false);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Levels.Add(logLevel);
    }

    // A run refused for what the caller gave (here no run role) is the caller's mistake, so it is a Warning and never an Error line on the host (FDW-6520).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARefusalForTheCallersRolesIsLoggedAtWarningNotError()
    {
        var log = new CapturingLogger();

        var result = await Build().AuthorizeScheduled(Reach, null, TenantId, null, log.ForOwner<PipelineRunAuthorityTests>(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        log.Levels.ShouldContain(LogLevel.Warning);
        log.Levels.ShouldNotContain(LogLevel.Error);
    }

    // FDW-8737: a person's start judged in a tenant other than the one they act in (the pipeline's, under ManualTriggerRecordsTenantOf = Pipeline):
    // the writes are admitted as that person in the stated tenant.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartJudgedInAnotherTenantIsJudgedAsThePersonInThatTenant()
    {
        var global = new Guid("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
        RolesCarryAll();
        EverythingVisible();
        WarehouseWritable();
        var tenant = new Mock<ITenant>();
        _tenants.Setup(t => t.Get(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(tenant.Object));

        var result = await Build().AuthorizeIn(PersonCaller(global, "DataEngineer"), DestinationStoreReach, ["DataEngineer"], TenantId,
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _runWrites.Verify(
            w => w.Admit(
                It.Is<IAuthenticationContext>(runner => runner.UserId == "22222222-2222-2222-2222-222222222222" && runner.ActiveTenantId == TenantId),
                "Nightly", It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // FDW-8754: a person's start in another tenant reads as that person there: the tenant view sees the data set, the person's view does not, so it is refused.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartInAnotherTenantReadsAsThePersonAndIsRefusedWhenThePersonMayNotReadWhatItReaches()
    {
        var global = new Guid("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
        RolesCarryAll();
        ConnectionsVisible("Main");
        StoreVisible("Store");
        _tenants.Setup(t => t.Get(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(Mock.Of<ITenant>()));
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _accessor.Current is TenantRunAuthenticationContext
                ? Result<IDataSetImplementationConfiguration>.Succeeded(DataSetOn("Main", "Store"))
                : Result<IDataSetImplementationConfiguration>.NoValue());
        var hostView = new TenantRunAuthenticationContext(PipelineId, "Nightly", TenantId, ["DataEngineer"], []);
        _accessor.Current = hostView;

        var result = await Build().AuthorizeIn(PersonCaller(global, "DataEngineer"), Reach, ["DataEngineer"], TenantId, NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("not visible");
        _accessor.Current.ShouldBeSameAs(hostView);
    }

    // FDW-8754: in the caller's own tenant the caller is the view, so nothing is read as another identity and no tenant is read.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartInTheCallersOwnTenantIsJudgedAsTheCallerAndReadsNoTenant()
    {
        RolesCarryAll();
        EverythingVisible();
        var caller = Caller(TenantId, "DataEngineer");
        _accessor.Current = caller;
        var readAs = new List<IAuthenticationContext?>();
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Callback(() => readAs.Add(_accessor.Current))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(DataSetOn("Main", "Store")));

        var result = await Build().AuthorizeIn(caller, Reach, ["DataEngineer"], TenantId, NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        readAs.ShouldAllBe(runner => ReferenceEquals(runner, caller));
        _tenants.Verify(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // The person still holds the roles they name, whatever tenant the start is judged in.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartJudgedInAnotherTenantIsRefusedForARoleThePersonDoesNotHold()
    {
        var result = await Build().AuthorizeIn(Caller(TenantId, "DataEngineer"), Reach, ["Admin"], TenantId,
            NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // FDW-8747: a run that acts as a granted person is judged in that person's view, not the tenant's. Here the tenant run sees the data set and the person
    // does not: the start is refused, where it was admitted and then failed when it ran as the person.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunActingAsAPersonWhoMayNotReadADataSetItReachesIsRefused()
    {
        var person = new Guid("55555555-5555-5555-5555-555555555555");
        RolesCarryAll();
        ConnectionsVisible("Main");
        StoreVisible("Store");
        _tenants.Setup(t => t.Get(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(Mock.Of<ITenant>()));
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _accessor.Current is TenantRunAuthenticationContext
                ? Result<IDataSetImplementationConfiguration>.Succeeded(DataSetOn("Main", "Store"))
                : Result<IDataSetImplementationConfiguration>.NoValue());
        var hostView = new TenantRunAuthenticationContext(PipelineId, "Nightly", TenantId, ["DataEngineer"], []);
        _accessor.Current = hostView;

        var result = await Build().AuthorizeScheduled(Reach, ["DataEngineer"], TenantId, person, NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("not visible");
        _accessor.Current.ShouldBeSameAs(hostView, "the caller before the judgment is restored after it");
    }

    // FDW-8747: the person's view is the ambient caller for the reads, narrowed to the run roles in the run's tenant.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunActingAsAPersonReadsAsThatPersonInTheRunsTenant()
    {
        var person = new Guid("55555555-5555-5555-5555-555555555555");
        RolesCarryAll();
        EverythingVisible();
        _tenants.Setup(t => t.Get(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(Mock.Of<ITenant>()));
        var readAs = new List<IAuthenticationContext?>();
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Callback(() => readAs.Add(_accessor.Current))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(DataSetOn("Main", "Store")));

        var result = await Build().AuthorizeScheduled(Reach, ["DataEngineer"], TenantId, person, NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        readAs.ShouldNotBeEmpty();
        readAs.ShouldAllBe(runner => runner != null && runner.UserId == person.ToString() && runner.ActiveTenantId == TenantId && runner.Roles.Contains("DataEngineer"));
        _accessor.Current.ShouldBeNull();
    }

    // FDW-8747: a run that acts as no person is judged in the view the host opens, as before.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunActingAsNoPersonReadsInTheHostsView()
    {
        RolesCarryAll();
        EverythingVisible();
        var hostView = new TenantRunAuthenticationContext(PipelineId, "Nightly", TenantId, ["DataEngineer"], []);
        _accessor.Current = hostView;
        var readAs = new List<IAuthenticationContext?>();
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Callback(() => readAs.Add(_accessor.Current))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(DataSetOn("Main", "Store")));

        var result = await Build().AuthorizeScheduled(Reach, ["DataEngineer"], TenantId, null, NullLogger<PipelineRunAuthorityTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        readAs.ShouldAllBe(runner => ReferenceEquals(runner, hostView));
        _tenants.Verify(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
