using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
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
    private static readonly PipelineReach Reach = new("Nightly", [new ReachedDataSet("Orders", false), new ReachedDataSet("OrdersCopy", true)], []);
    private static readonly PipelineReach StoreReach = new(
        "Nightly", [new ReachedDataSet("OrdersCopy", true)], [new ReachedContainer("Feeds", "orders/v1", "orders", false)]);
    private static readonly PipelineReach DestinationStoreReach = new(
        "Nightly", [new ReachedDataSet("Orders", false)], [new ReachedContainer("Warehouse", "orders/v1", "orders", true)]);

    private readonly Mock<IRoleGrants> _grants = new();
    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new();
    private readonly Mock<IConnectionConfigurationProvider> _connections = new();
    private readonly Dictionary<string, Guid> _connectionIds = new(StringComparer.Ordinal);
    private readonly Mock<IDataStoreProvider> _dataStores = new();

    // A container the caller's recorded read does not find is one recorded where the caller cannot see it, in these tests (FDW-7988): the words of the refusal stay those of today.
    private readonly Mock<IUnrecordedContainerJudgment> _unrecorded = new();

    public PipelineRunAuthorityTests()
        => _unrecorded
            .Setup(j => j.Judge(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string store, string path, string container, CancellationToken _) => GenericResult<UnrecordedContainerStanding>.Success(
                UnrecordedContainerStanding.Refused($"container '{container}' in path '{path}' of data store '{store}' is not visible to the caller")));

    // How the data store provider says a store or a container is not there for the caller: a failure in the Missing category (a 3xxxx number).
    private static GenericMessage Missing() => new GenericMessage(MessageSeverity.Error, "not there for this caller", "DATA-31100");

    // A lookup that broke: no category, so it is not an answer about the caller's access.
    private static GenericMessage Broke() => new GenericMessage(MessageSeverity.Error, "the lookup broke");

    private static void ShouldBeTheLookupsOwnFailure(IGenericResult result)
    {
        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the lookup broke");
        result.Code.ShouldNotBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
    }

    private PipelineRunAuthority Build() => new(_grants.Object, _dataSets.Object, _connections.Object, _dataStores.Object, _unrecorded.Object, NestingThatPasses());

    // The nesting check passes: these tests judge no nested data set; GraphDataSetsARunReaches.feature judges the check's own answers (FDW-8269).
    private static IDataSetNestingCheck NestingThatPasses()
    {
        var nesting = new Mock<IDataSetNestingCheck>();
        nesting.Setup(n => n.Check(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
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

    private void RolesCarry(params string[] permissions)
        => _grants
            .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success(permissions));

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
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(default!));
        foreach (var name in dataSets)
        {
            _dataSets
                .Setup(p => p.Get(name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(DataSetOn("Main", "Store")));
        }
    }

    // Each named connection is visible by its id, which is how the start reads the connection that serves a data store (FDW-8247); every other id
    // is not visible.
    private void ConnectionsVisible(params string[] names)
    {
        _connections
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(default!));
        foreach (var name in names)
        {
            var connection = new Mock<IConnectionImplementationConfiguration>();
            connection.SetupProperty(c => c.Name, name);
            _connections
                .Setup(p => p.Get(ConnectionIdOf(name), It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(connection.Object));
        }
    }

    // Every store of these tests is served by the connection "Main".
    private void StoreVisible(string name, bool declaredByHost = false)
    {
        _dataStores
            .Setup(p => p.GetReference(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Success(new DataStoreReference(name, ConnectionIdOf("Main"), declaredByHost)));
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
                ? GenericResult<IDataContainer>.Success(Mock.Of<IDataContainer>())
                : GenericResult<IDataContainer>.Failure(Missing()));

    // Everything the plain reach touches is visible: both data sets, the connection and the store behind them.
    private void EverythingVisible()
    {
        Visible("Orders", "OrdersCopy");
        ConnectionsVisible("Main");
        StoreVisible("Store");
    }

    private void RolesCarryAll() => RolesCarry(
        "datasets:read", "datasets:write", "connections:read", "connections:write", "datastores:read", "datastores:write");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunWithNoRoleIsRefused()
    {
        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, [],
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task NoRolesAtAllIsRefusedRatherThanReadAsAnEmptyList()
    {
        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, null,
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerActingInNoTenantIsRefused()
    {
        var result = await Build().Authorize(Caller(null, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerCannotStartARunWithARoleTheyDoNotHold()
    {
        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["Admin"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task RolesThatCannotWriteTheDestinationAreRefused()
    {
        RolesCarry("datasets:read", "connections:read", "connections:write", "datastores:read", "datastores:write");
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataReader"), Reach, ["DataReader"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            .ReturnsAsync(GenericResult<DataStoreReference>.Failure(Missing()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
        var reach = new PipelineReach("Nightly", [new ReachedDataSet("Orders", false), new ReachedDataSet("Rejects", true)], []);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
        var reach = new PipelineReach("Nightly", [], [new ReachedContainer("Reference", "ref/v1", "customers", false)]);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
        var reach = new PipelineReach("Nightly", [], [new ReachedContainer("Feeds", "orders/v1", "orders", true)]);

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AGrantThatSucceedsWithNothingIsAFailureNotAnAcceptance()
    {
        _grants
            .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success(null!));
        EverythingVisible();

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AFailedGrantIsAFailure()
    {
        _grants
            .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Failure(Mock.Of<IGenericMessage>()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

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
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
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

        var result = await Build().AuthorizeScheduled(Reach, ["DataEngineer"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScheduledRunWithNoRolesIsRefused()
    {
        var result = await Build().AuthorizeScheduled(Reach, null, NullLogger.Instance, TestContext.Current.CancellationToken);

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

        var result = await Build().AuthorizeScheduled(Reach, ["DataReader"],
            NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    // FDW-3630: a lookup answers three ways, and only two of them are the caller's access. A lookup that broke is its own failure with its own messages, not a refusal of the run.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADataSetLookupThatBrokeIsItsOwnFailureAndNotARefusal()
    {
        RolesCarryAll();
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Failure(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger.Instance, TestContext.Current.CancellationToken);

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
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Failure(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger.Instance, TestContext.Current.CancellationToken);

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
            .ReturnsAsync(GenericResult<DataStoreReference>.Failure(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger.Instance, TestContext.Current.CancellationToken);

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
            .ReturnsAsync(GenericResult<DataStoreReference>.Failure(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"], NullLogger.Instance, TestContext.Current.CancellationToken);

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
            .ReturnsAsync(GenericResult<IDataContainer>.Failure(Broke()));

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"], NullLogger.Instance, TestContext.Current.CancellationToken);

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

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), Reach, ["DataEngineer"], NullLogger.Instance, TestContext.Current.CancellationToken);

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

        var result = await Build().Authorize(Caller(TenantId, "DataEngineer"), StoreReach, ["DataEngineer"], NullLogger.Instance, TestContext.Current.CancellationToken);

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

        var result = await Build().AuthorizeScheduled(Reach, null, log, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        log.Levels.ShouldContain(LogLevel.Warning);
        log.Levels.ShouldNotContain(LogLevel.Error);
    }
}
