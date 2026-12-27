using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-10867 (revision 5): a configuration read by name under a system context carrying tenant A finds A's own rows — a row
/// narrowed to an organization and a Restricted row among them — and the shared (global, default) rows, and never another
/// tenant's row of the same name. The provider reads the tenant from the gateway and scopes the read to it.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class SystemContextProviderReadTests
{
    private const string Store = "PlatformConfiguration";

    private static readonly Guid Acme = Guid.Parse("10867000-0000-0000-0000-0000000000a1");
    private static readonly Guid Beta = Guid.Parse("10867000-0000-0000-0000-0000000000b2");
    private static readonly Guid AcmeOrgWidget = Guid.Parse("10867000-0000-0000-0000-000000000001");
    private static readonly Guid BetaWidget = Guid.Parse("10867000-0000-0000-0000-000000000002");
    private static readonly Guid GlobalDepot = Guid.Parse("10867000-0000-0000-0000-000000000003");
    private static readonly Guid BetaOnly = Guid.Parse("10867000-0000-0000-0000-000000000004");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASystemContextForATenantFindsItsOwnRowAndNotAnothersOfTheSameName()
    {
        // A's "Widget" stands for one of A's own rows a person would not see without a context (narrowed to an organization,
        // or Restricted); the scope does not filter it out. B's "Widget" is another tenant's row of the same name.
        var provider = Provider(
            Row(AcmeOrgWidget, "Widget", Acme),
            Row(BetaWidget, "Widget", Beta));

        var read = await provider.Get("Widget", TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(AcmeOrgWidget);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASystemContextForATenantFindsASharedRowByName()
    {
        var provider = Provider(Row(GlobalDepot, "Depot", PlatformTenants.GlobalTenant));

        var read = await provider.Get("Depot", TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(GlobalDepot);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASystemContextForATenantDoesNotFindAnotherTenantsRowByName()
    {
        var provider = Provider(Row(BetaOnly, "Ledger", Beta));

        var read = await provider.Get("Ledger", TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeNull();
    }

    private static WorkspaceDomainConfiguration Row(Guid id, string name, Guid tenant) => new()
    {
        Id = id, Name = name, Domain = "Workspace", Implementation = WorkspaceConfigurationProvider.ImplementationName, TenantId = tenant,
    };

    // A real provider over a store that holds the domain rows and answers a read as its filter states, under a system context for A.
    private static WorkspaceConfigurationProvider Provider(params WorkspaceDomainConfiguration[] rows)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(true, "WorkspaceConfiguration")]);
        gateway.SetupGet(g => g.SystemContextTenant).Returns(Acme);
        gateway.Setup(g => g.Execute<IEnumerable<WorkspaceDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<WorkspaceDomainConfiguration>>.Success(
                rows.Where(row => command is not IQueryCommand { Filter.Root: { } root } || Meets(root, row)).ToList()));

        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));

        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));
        var writer = new Mock<IDescriptionWriter>();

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
        return implementation.Object;
    }

    // The table answers a read as its filter states. Every row held is current and not deleted; a group's operator decides,
    // and an In condition admits a row whose value is one of the listed ones.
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
        if (column is null)
            return true;

        var held = column.GetValue(row);
        return condition.Value is IEnumerable many and not string
            ? many.Cast<object?>().Any(value => Equals(value, held))
            : Equals(condition.Value, held);
    }
}
