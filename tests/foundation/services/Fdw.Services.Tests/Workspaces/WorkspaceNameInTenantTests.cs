using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Tests.Configuration;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>FDW-10677: a workspace's name is its own within its tenant, and a text finds a workspace by its name or by its id.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceNameInTenantTests
{
    private const string Store = "PlatformConfiguration";

    private static readonly Guid Acme = Guid.Parse("10677000-0000-0000-0000-0000000000a1");
    private static readonly Guid SharedDepot = Guid.Parse("10677000-0000-0000-0000-000000000001");
    private static readonly Guid AcmeDepot = Guid.Parse("10677000-0000-0000-0000-000000000002");

    private readonly List<IDataCommand> _writes = [];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATextThatIsAnIdFindsThatWorkspace()
    {
        var provider = Provider(Row(SharedDepot, "Depot", PlatformTenants.GlobalTenant), Row(AcmeDepot, "Depot", Acme));

        var read = await provider.Get(AcmeDepot.ToString("D"), TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        var found = read.Value.ShouldNotBeNull();
        found.Id.ShouldBe(AcmeDepot);
        found.Name.ShouldBe("Depot");
        found.TenantId.ShouldBe(Acme);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ANameTwoTenantsUseIsRefusedAndShowsBothWorkspaces()
    {
        var provider = Provider(Row(SharedDepot, "Depot", PlatformTenants.GlobalTenant), Row(AcmeDepot, "Depot", Acme));

        var read = await provider.Get("Depot", TestContext.Current.CancellationToken);

        read.Code.ShouldNotBeNull().Name.ShouldBe("ConfigurationNameAmbiguous");
        var shown = read.Details.ShouldNotBeNull().Data["ids"].ShouldBeOfType<string>();
        shown.ShouldContain($"{SharedDepot:D} 'Depot' of tenant {PlatformTenants.GlobalTenant:D}");
        shown.ShouldContain($"{AcmeDepot:D} 'Depot' of tenant {Acme:D}");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATextThatIsOneWorkspacesIdAndAnothersNameIsRefused()
    {
        var provider = Provider(Row(SharedDepot, "Depot", PlatformTenants.GlobalTenant), Row(AcmeDepot, SharedDepot.ToString("D"), Acme));

        var read = await provider.Get(SharedDepot.ToString("D"), TestContext.Current.CancellationToken);

        read.Code.ShouldNotBeNull().Name.ShouldBe("ConfigurationNameAmbiguous");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATenantMakesAWorkspaceWithTheNameOfASharedOne()
    {
        var made = await Create(Provider(Row(SharedDepot, "Depot", PlatformTenants.GlobalTenant)), Acme);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        var written = _writes.OfType<IDataCommandWithInput>().Select(command => command.InputData).OfType<WorkspaceDomainConfiguration>().ShouldHaveSingleItem();
        written.Id.ShouldBe(AcmeDepot);
        written.TenantId.ShouldBe(Acme);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ANameTheTenantAlreadyUsesIsRefused()
    {
        var made = await Create(Provider(Row(SharedDepot, "Depot", Acme)), Acme);

        made.IsFailure.ShouldBeTrue();
        made.Messages[^1].Code.ShouldBe("SERVICES-40001");
        _writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWorkspaceWithNoTenantIsNotWritten()
    {
        var made = await Create(Provider(), null);

        made.IsFailure.ShouldBeTrue();
        made.Messages[^1].Code.ShouldBe("SERVICES-60013");
        _writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void ATextThatIsNotAnIdIsReadByNameOnly()
    {
        var find = new DomainConfigurationCommand<WorkspaceDomainConfiguration>("Workspace").Find(Store, "workspace", "Depot");

        var root = find.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        root.Nodes.OfType<IFilterCondition>().Select(condition => condition.PropertyName).ShouldBe(["Name", "IsCurrent", "IsDeleted"]);
    }

    private static WorkspaceDomainConfiguration Row(Guid id, string name, Guid tenant) => new()
    {
        Id = id, Name = name, Domain = "Workspace", Implementation = WorkspaceConfigurationProvider.ImplementationName, TenantId = tenant,
    };

    private static Task<IGenericResult> Create(WorkspaceConfigurationProvider provider, Guid? tenant)
        => provider.Create(
            new WorkspaceConfiguration { Id = AcmeDepot, TenantId = tenant }, "Workspace", WorkspaceConfigurationProvider.ImplementationName, "Depot",
            TestContext.Current.CancellationToken);

    // A real provider over a store that holds the domain rows.
    private WorkspaceConfigurationProvider Provider(params WorkspaceDomainConfiguration[] rows)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(true, "WorkspaceConfiguration")]);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataGatewayTransaction>.Success(new RecordingTransaction(gateway.Object)));
        gateway.Setup(g => g.Execute<IEnumerable<WorkspaceDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<WorkspaceDomainConfiguration>>.Success(
                rows.Where(row => command is not IQueryCommand { Filter.Root: { } root } || Meets(root, row)).ToList()));
        gateway.Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => _writes.Add(command))
            .ReturnsAsync(() => GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], StoredChangeRefusalTests.Row(("RowId", 8)))));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));

        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));
        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var provider = new WorkspaceConfigurationProvider(
            NullLogger<WorkspaceConfigurationProvider>.Instance, gateways.Object, Store, "pipe", "TestRootDomain", writer.Object, queries.Object);
        var registered = provider.Register(WorkspaceConfigurationProvider.ImplementationName, Implementation());
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }

    private static IConfigurationWriteParticipant<IWorkspaceImplementationConfiguration> Implementation()
    {
        var implementation = new Mock<IConfigurationWriteParticipant<IWorkspaceImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(WorkspaceConfiguration));
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) => GenericResult<IWorkspaceImplementationConfiguration>.Success(new WorkspaceConfiguration { Id = id }));
        implementation.Setup(p => p.Save(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope unit, CancellationToken token) =>
                unit.Write(
                    new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [record.Id], markDeleted: false),
                    new DataStoreTarget(Store, "pipe", "WorkspaceConfiguration"), token));
        return implementation.Object;
    }

    // The table answers a read as its filter states. Every row held is current and not deleted.
    private static bool Meets(IFilterNode node, WorkspaceDomainConfiguration row)
    {
        if (node is FilterGroup group)
        {
            return group.Operator == LogicalOperator.Or
                ? group.Nodes.Any(child => Meets(child, row))
                : group.Nodes.All(child => Meets(child, row));
        }

        var condition = (IFilterCondition)node;
        var column = typeof(WorkspaceDomainConfiguration).GetProperty(condition.PropertyName);
        return column is null || Equals(condition.Value, column.GetValue(row));
    }
}
