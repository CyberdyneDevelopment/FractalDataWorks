using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Tests.TestSupport;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// A pipeline another run starts is judged for what it reaches as any start is (FDW-8530): the same authority, as the run acts (its tenant, its roles and the person it acts as), over the
/// pipeline read whole and the values the start gives it.
/// </summary>
public sealed class PipelineRunStartJudgmentTests
{
    private static readonly Guid TenantId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PersonId = new("22222222-2222-2222-2222-222222222222");
    // A stored pipeline has an id: it is the principal of a run that acts as no person.
    private static readonly Guid PipelineId = new("33333333-3333-3333-3333-333333333333");

    private readonly Mock<IRoleGrants> _grants = new();
    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new();
    private readonly Mock<IConnectionConfigurationProvider> _connections = new();
    private readonly Mock<IDataStoreProvider> _dataStores = new();
    private readonly Mock<ITenantProvider> _tenants = new();
    private readonly Mock<IDataStoreRunWrites> _runWrites = new();

    public PipelineRunStartJudgmentTests()
    {
        _runWrites
            .Setup(w => w.Admit(
                It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        // PipelineRunAuthority's record-only reads answer from the by-name/by-id setup these tests hold (FDW-10803).
        _dataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => _dataSets.Object.Get(name, ct));
        _connections
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, int level, ConfigurationReadOptions options, CancellationToken ct) => _connections.Object.Get(id, ct));
    }

    private PipelineRunStartJudgment Build()
    {
        var nesting = new Mock<IDataSetNestingCheck>();
        nesting.Setup(n => n.Check(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        return new PipelineRunStartJudgment(
            new PipelineRunAuthority(
                _grants.Object, _dataSets.Object, _connections.Object, _dataStores.Object, Mock.Of<IUnrecordedContainerJudgment>(),
                nesting.Object, _runWrites.Object, _tenants.Object, new AuthenticationContextAccessor()));
    }

    private static PipelineRunStart Start(params string[] roles) => Start(null, roles);

    private static PipelineRunStart Start(Guid? person, params string[] roles) => new()
    {
        ParentExecutionId = Guid.NewGuid(),
        PipelineName = "Nightly",
        TenantId = TenantId,
        RunRoles = roles,
        TriggerSource = "Step:Child",
        Parameters = [],
        AwaitCompletion = false,
        PersonId = person
    };

    private static GraphPipelineConfiguration ReadsOrders() => new()
    {
        Id = PipelineId,
        Name = "Nightly",
        Components = [new PipelineComponentConfiguration { Name = "Source", ComponentType = "DataSetSource", DataSetName = "Orders" }],
    };

    private void RolesCarry(params string[] permissions) => _grants
        .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success(permissions));

    // Orders is visible to the run, on the data store "Store" of the connection "Main".
    private void OrdersVisible()
    {
        var dataSet = new Mock<IDataSetImplementationConfiguration>();
        dataSet.SetupGet(d => d.Implementation).Returns("Simple");
        dataSet.SetupGet(d => d.Sources).Returns([new DataSetSourceConfiguration { ConnectionName = "Main", DataStoreName = "Store" }]);
        _dataSets
            .Setup(p => p.Get("Orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(dataSet.Object));
    }

    // A container the child writes, in a store the run may reach on the connection "Main".
    private void WarehouseReachable()
    {
        RolesCarry("datasets:read", "datasets:write", "connections:read", "connections:write", "datastores:read", "datastores:write");
        var main = new Mock<IConnectionImplementationConfiguration>();
        main.SetupProperty(c => c.Name, "Main");
        var connectionId = Guid.CreateVersion7();
        _connections
            .Setup(p => p.Get(connectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(main.Object));
        _dataStores
            .Setup(p => p.GetReference("Warehouse", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Success(new DataStoreReference("Warehouse", connectionId, false)));
        _dataStores
            .Setup(p => p.Get("Warehouse", "orders/v1", "orders-clean", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataContainer>.Success(Mock.Of<IDataContainer>()));
    }

    private static GraphPipelineConfiguration WritesTheWarehouse() => new()
    {
        Id = PipelineId,
        Name = "Nightly",
        Components = [new PipelineComponentConfiguration
        {
            Name = "Destination", ComponentType = "ContainerDestination", DataStoreName = "Warehouse", PathName = "orders/v1", ContainerName = "orders-clean"
        }],
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AChildThatWritesAContainerAnotherWorkspaceOwnsIsRefusedByTheOwnersJudgmentBeforeItRuns()
    {
        WarehouseReachable();
        _runWrites
            .Setup(w => w.Admit(
                It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new GenericMessage("the setting DataStoreOwnerNonMemberWrite is Refuse")));

        var result = await Build().Judge(Start("etl-runner"), WritesTheWarehouse(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("DataStoreOwnerNonMemberWrite");
        _runWrites.Verify(
            w => w.Admit(
                It.Is<IAuthenticationContext>(runner => runner is TenantRunAuthenticationContext && runner.ActiveTenantId == TenantId && runner.Roles.Contains("etl-runner")),
                "Nightly",
                It.Is<IReadOnlyList<DataStoreRunTarget>>(targets => targets.Contains(new DataStoreRunTarget("Warehouse", "orders/v1", "orders-clean"))),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStartInATenantReachesTheTenantsOwnStoreWhenAnotherTenantHasOneOfTheName()
    {
        WarehouseReachable();
        var connection = Guid.CreateVersion7();
        var main = new Mock<IConnectionImplementationConfiguration>();
        main.SetupProperty(c => c.Name, "Main");
        _connections
            .Setup(p => p.Get(connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(main.Object));
        var stores = new ConfiguredDataStoreProvider(
            null,
            StoredDataStores.Readable(
                TenantRows<DataStoreDomainConfiguration>.UnderASystemContextOf(
                    TenantId,
                    StoredDataStores.Domain,
                    (StoredDataStores.Row(Guid.CreateVersion7(), "Warehouse", Guid.CreateVersion7()), Guid.CreateVersion7()),
                    (StoredDataStores.Row(Guid.CreateVersion7(), "Warehouse", connection), TenantId))),
            Mock.Of<IDataStoreBuilderSelector>());
        _dataStores
            .Setup(p => p.GetReference("Warehouse", It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken ct) => stores.GetReference(name, ct));

        var result = await Build().Judge(Start("etl-runner"), WritesTheWarehouse(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _connections.Verify(p => p.Get(connection, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AChildTheStartingRunActsForAPersonIsJudgedAsThatPerson()
    {
        WarehouseReachable();
        _tenants.Setup(t => t.Get(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<ITenant>.Success(Mock.Of<ITenant>()));

        var result = await Build().Judge(Start(PersonId, "etl-runner"), WritesTheWarehouse(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _runWrites.Verify(
            w => w.Admit(
                It.Is<IAuthenticationContext>(runner => runner.UserId == PersonId.ToString() && runner.Roles.Contains("etl-runner")),
                "Nightly", It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AChildThatReadsADataSetItsRolesDoNotCarryIsRefusedAsAnyStartIs()
    {
        RolesCarry("connections:read");
        OrdersVisible();

        var result = await Build().Judge(Start("etl-runner"), ReadsOrders(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("datasets:read");
        result.CurrentMessage.ShouldContain("Orders");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AChildThatReadsADataSetNotVisibleToTheRunIsRefused()
    {
        RolesCarry("datasets:read", "connections:read", "datastores:read");
        _dataSets
            .Setup(p => p.Get("Orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(default!));

        var result = await Build().Judge(Start("etl-runner"), ReadsOrders(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("not visible");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AChildThatUsesNothingNeedsOnlyRolesThatExpand()
    {
        RolesCarry();

        var result = await Build().Judge(Start("etl-runner"), new GraphPipelineConfiguration { Name = "Nightly" }, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _grants.Verify(g => g.Get(It.Is<IReadOnlyList<string>>(roles => roles.Count == 1 && roles[0] == "etl-runner"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AChildStartedWithNoRoleIsRefusedWithoutReadingAnyGrant()
    {
        var result = await Build().Judge(Start(), new GraphPipelineConfiguration { Name = "Nightly" }, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APipelineThatIsNotAGraphHasNoReadingOfWhatItReachesAndIsRefused()
    {
        var other = new Mock<IPipelineImplementationConfiguration>();
        other.SetupGet(p => p.Name).Returns("Odd");

        var result = await Build().Judge(Start("etl-runner"), other.Object, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("not a graph pipeline");
        _grants.Verify(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
