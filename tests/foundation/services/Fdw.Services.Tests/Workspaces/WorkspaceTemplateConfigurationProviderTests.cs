using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tests.Configuration;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-10689: a workspace template's name is its own within its tenant only, so a tenant can have its own version of a shared one. FDW-10905: the global and the default
/// tenant, whose templates every tenant reads, have one template of a name between them.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceTemplateConfigurationProviderTests
{
    private const string Domain = "WorkspaceTemplate";

    private static readonly Guid SharedData = Guid.Parse("10689000-0000-0000-0000-000000000001");
    private static readonly Guid Acme = Guid.Parse("10689000-0000-0000-0000-0000000000a1");
    private static readonly Guid DefaultRoom = Guid.Parse("10689000-0000-0000-0000-000000000002");

    private readonly List<WorkspaceTemplateDomainConfiguration> _rows = [Row(SharedData, "Data", PlatformTenants.GlobalTenant)];
    private readonly List<IDataCommand> _writes = [];
    private readonly WorkspaceTemplateConfigurationProvider _provider;

    public WorkspaceTemplateConfigurationProviderTests()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(true, "WorkspaceTemplateConfiguration")]);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataGatewayTransaction>.Success(new RecordingTransaction(gateway.Object)));
        gateway.Setup(g => g.Execute<IEnumerable<WorkspaceTemplateDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<WorkspaceTemplateDomainConfiguration>>.Success(
                _rows.Where(row => command is not IQueryCommand { Filter.Root: { } root } || Meets(root, row)).ToList()));
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success([]));
        gateway.Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => _writes.Add(command))
            .ReturnsAsync(() => GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], StoredChangeRefusalTests.Row(("RowId", 8)))));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        _provider = new WorkspaceTemplateConfigurationProvider(
            NullLogger<WorkspaceTemplateConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "pipe", "TestRootDomain");
        var registered = _provider.Register(WorkspaceTemplateConfigurationProvider.ImplementationName, new WorkspaceTemplateImplementationConfigurationProvider(
            NullLogger<WorkspaceTemplateImplementationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "pipe", "WorkspaceTemplateConfiguration"));
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATenantMakesItsOwnTemplateWithTheNameOfASharedOne()
    {
        var own = Guid.NewGuid();

        var made = await Create(own, Acme);

        var written = _writes.OfType<IDataCommandWithInput>().Select(command => command.InputData).OfType<WorkspaceTemplateDomainConfiguration>().ShouldHaveSingleItem(made.CurrentMessage);
        written.Id.ShouldBe(own);
        written.Name.ShouldBe("Data");
        written.TenantId.ShouldBe(Acme);
        _writes.OfType<IConfigurationRetireCommand>().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASecondTemplateOfTheNameInTheSameTenantIsRefused()
    {
        var made = await Create(Guid.NewGuid(), PlatformTenants.GlobalTenant);

        made.IsFailure.ShouldBeTrue();
        _writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADefaultTenantTemplateWithTheNameOfAGlobalOneIsRefused()
        => ShouldBeRefusedFor(await Create(Guid.NewGuid(), PlatformTenants.DefaultTenant), SharedData, PlatformTenants.GlobalTenant);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGlobalTemplateWithTheNameOfADefaultTenantOneIsRefused()
    {
        _rows.Clear();
        _rows.Add(Row(DefaultRoom, "Data", PlatformTenants.DefaultTenant));

        ShouldBeRefusedFor(await Create(Guid.NewGuid(), PlatformTenants.GlobalTenant), DefaultRoom, PlatformTenants.DefaultTenant);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADefaultTenantTemplateIsNotRenamedToTheNameOfAGlobalOne()
    {
        _rows.Add(Row(DefaultRoom, "Room", PlatformTenants.DefaultTenant));

        var renamed = await _provider.Update(
            Record(DefaultRoom, PlatformTenants.DefaultTenant), Domain, WorkspaceTemplateConfigurationProvider.ImplementationName, "Data", TestContext.Current.CancellationToken);

        ShouldBeRefusedFor(renamed, SharedData, PlatformTenants.GlobalTenant);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADefaultTenantTemplateTakesANameOnlyAnOrdinaryTenantHas()
    {
        _rows.Clear();
        _rows.Add(Row(DefaultRoom, "Data", Acme));

        var made = await Create(Guid.NewGuid(), PlatformTenants.DefaultTenant);

        _writes.OfType<IDataCommandWithInput>().Select(command => command.InputData).OfType<WorkspaceTemplateDomainConfiguration>().ShouldHaveSingleItem(made.CurrentMessage)
            .TenantId.ShouldBe(PlatformTenants.DefaultTenant);
    }

    private static WorkspaceTemplateDomainConfiguration Row(Guid id, string name, Guid tenant) => new()
    {
        Id = id, Name = name, Domain = Domain, Implementation = WorkspaceTemplateConfigurationProvider.ImplementationName, TenantId = tenant,
    };

    private static WorkspaceTemplateConfiguration Record(Guid id, Guid tenant)
        => new() { Id = id, TenantId = tenant, SingularName = "Data workspace", PluralName = "Data workspaces" };

    private void ShouldBeRefusedFor(IGenericResult write, Guid other, Guid otherTenant)
    {
        write.IsFailure.ShouldBeTrue();
        write.Messages[^1].Code.ShouldBe("SERVICES-41064");
        var message = write.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain(other.ToString());
        message.ShouldContain(otherTenant.ToString());
        _writes.ShouldBeEmpty();
    }

    private Task<IGenericResult> Create(Guid id, Guid tenant)
        => _provider.Create(Record(id, tenant), Domain, WorkspaceTemplateConfigurationProvider.ImplementationName, "Data", TestContext.Current.CancellationToken);

    // The table answers a read as its filter states. Every row held is current and not deleted.
    private static bool Meets(IFilterNode node, WorkspaceTemplateDomainConfiguration row)
    {
        if (node is FilterGroup group)
        {
            return group.Operator == LogicalOperator.Or
                ? group.Nodes.Any(child => Meets(child, row))
                : group.Nodes.All(child => Meets(child, row));
        }

        var condition = (IFilterCondition)node;
        var column = typeof(WorkspaceTemplateDomainConfiguration).GetProperty(condition.PropertyName);
        if (column is null)
            return true;

        var held = column.GetValue(row);
        return condition.Value is IEnumerable many and not string
            ? many.Cast<object?>().Any(value => Equals(value, held))
            : Equals(condition.Value, held);
    }
}
