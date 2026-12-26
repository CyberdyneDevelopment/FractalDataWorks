using System;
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

/// <summary>FDW-10689: a workspace template's name is its own within its tenant only, so a tenant can have its own version of a shared one.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceTemplateConfigurationProviderTests
{
    private const string Domain = "WorkspaceTemplate";

    private static readonly Guid SharedData = Guid.Parse("10689000-0000-0000-0000-000000000001");
    private static readonly Guid Acme = Guid.Parse("10689000-0000-0000-0000-0000000000a1");

    private readonly List<IDataCommand> _writes = [];
    private readonly WorkspaceTemplateConfigurationProvider _provider;

    public WorkspaceTemplateConfigurationProviderTests()
    {
        WorkspaceTemplateDomainConfiguration[] rows =
        [
            new()
            {
                Id = SharedData, Name = "Data", Domain = Domain, Implementation = WorkspaceTemplateConfigurationProvider.ImplementationName, TenantId = PlatformTenants.GlobalTenant,
            },
        ];
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(true, "WorkspaceTemplateConfiguration")]);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataGatewayTransaction>.Success(new RecordingTransaction(gateway.Object)));
        gateway.Setup(g => g.Execute<IEnumerable<WorkspaceTemplateDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<WorkspaceTemplateDomainConfiguration>>.Success(
                rows.Where(row => command is not IQueryCommand { Filter.Root: { } root } || Meets(root, row)).ToList()));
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

    private Task<IGenericResult> Create(Guid id, Guid tenant)
        => _provider.Create(
            new WorkspaceTemplateConfiguration { Id = id, TenantId = tenant, SingularName = "Data workspace", PluralName = "Data workspaces" },
            Domain, WorkspaceTemplateConfigurationProvider.ImplementationName, "Data", TestContext.Current.CancellationToken);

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
        return column is null || Equals(condition.Value, column.GetValue(row));
    }
}
