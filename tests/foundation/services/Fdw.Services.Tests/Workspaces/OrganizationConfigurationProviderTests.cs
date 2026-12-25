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
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Tests.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Organizations;
using Fdw.Services.Organizations.Configuration;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>FDW-9990: an organization is read whole with its tenant, slug and flags, and its name is its own within its tenant only.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class OrganizationConfigurationProviderTests
{
    private static readonly Guid Acme = Guid.Parse("99900000-0000-0000-0000-0000000000c1");
    private static readonly Guid Globex = Guid.Parse("99900000-0000-0000-0000-0000000000c2");
    private static readonly Guid AcmeSales = Guid.Parse("99900000-0000-0000-0000-000000000011");
    private static readonly Guid Workspace = Guid.Parse("99900000-0000-0000-0000-0000000000d1");

    private readonly List<IDataCommand> _writes = [];
    private readonly OrganizationConfigurationProvider _provider;

    public OrganizationConfigurationProviderTests()
    {
        OrganizationDomainConfiguration[] rows =
        [
            new()
            {
                Id = AcmeSales, Name = "Sales", Domain = "Organization", Implementation = "Organization", TenantId = Acme, Slug = "sales",
                IsDefault = true, IsActive = true, DefaultWorkspaceId = Workspace,
            },
        ];
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(true, "OrganizationConfiguration")]);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataGatewayTransaction>.Success(new RecordingTransaction(gateway.Object)));
        gateway.Setup(g => g.Execute<IEnumerable<OrganizationDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<OrganizationDomainConfiguration>>.Success(
                rows.Where(row => command is not IQueryCommand { Filter.Root: { } root } || Meets(root, row)).ToList()));
        gateway.Setup(g => g.Execute<IEnumerable<OrganizationImplementationConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<OrganizationImplementationConfiguration>>.Success([new OrganizationImplementationConfiguration()]));
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(RowsFor(command)));
        gateway.Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => _writes.Add(command))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<ConfigurationWriteResult>.Success(command is IConfigurationRetireCommand
                ? new ConfigurationWriteResult([StoredChangeRefusalTests.Row(("RowId", 7))], null)
                : new ConfigurationWriteResult([], StoredChangeRefusalTests.Row(("RowId", 8)))));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        _provider = new OrganizationConfigurationProvider(
            NullLogger<OrganizationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "pipe", "TestRootDomain");
        var registered = _provider.Register("Organization", new OrganizationImplementationConfigurationProvider(
            NullLogger<OrganizationImplementationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "pipe", "OrganizationConfiguration"));
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Sales")]
    [InlineData("sales")]
    public async Task AnOrganizationIsReadWholeByItsNameOrItsSlugWithItsTenantAndFlags(string text)
    {
        var read = await _provider.Get(text, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        var organization = read.Value.ShouldNotBeNull();
        organization.Id.ShouldBe(AcmeSales);
        organization.Name.ShouldBe("Sales");
        organization.TenantId.ShouldBe(Acme);
        organization.Slug.ShouldBe("sales");
        organization.IsDefault.ShouldBeTrue();
        organization.IsActive.ShouldBeTrue();
        organization.DefaultWorkspaceId.ShouldBe(Workspace);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationThatIsNotThereIsASuccessWithNoValue()
    {
        var found = await _provider.Get(Guid.NewGuid(), TestContext.Current.CancellationToken);

        found.IsSuccess.ShouldBeTrue(found.CurrentMessage);
        found.Value.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheDefaultOrganizationIsTheTenantsOwnAndATenantWithNoneIsNotFound()
    {
        var acme = await _provider.GetDefault(Acme, TestContext.Current.CancellationToken);
        var globex = await _provider.GetDefault(Globex, TestContext.Current.CancellationToken);

        acme.IsSuccess.ShouldBeTrue(acme.CurrentMessage);
        acme.Value.ShouldNotBeNull().Id.ShouldBe(AcmeSales);
        globex.IsFailure.ShouldBeTrue();
        globex.Messages[^1].Code.ShouldBe("ORGLOOKUP-30002");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ANameAnotherTenantUsesMakesANewOrganizationAndLeavesTheOtherAlone()
    {
        var made = await _provider.Save(
            new OrganizationImplementationConfiguration { Id = Guid.NewGuid(), TenantId = Globex, Slug = "sales", IsActive = true, DefaultWorkspaceId = Workspace },
            "Organization", "Organization", "Sales", TestContext.Current.CancellationToken);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        _writes.OfType<IConfigurationRetireCommand>().ShouldBeEmpty();
        var written = Written();
        written.Id.ShouldNotBe(AcmeSales);
        written.TenantId.ShouldBe(Globex);
        written.Name.ShouldBe("Sales");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeKeepsEveryFieldItDoesNotTouch()
    {
        var changed = await _provider.Change(
            AcmeSales,
            organization =>
            {
                organization.IsActive = false;
                return GenericResult.Success();
            },
            TestContext.Current.CancellationToken);

        changed.IsSuccess.ShouldBeTrue(changed.CurrentMessage);
        var written = Written();
        written.Id.ShouldBe(AcmeSales);
        written.IsActive.ShouldBeFalse();
        written.TenantId.ShouldBe(Acme);
        written.Slug.ShouldBe("sales");
        written.IsDefault.ShouldBeTrue();
        written.DefaultWorkspaceId.ShouldBe(Workspace);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ASingleTenantHostRegistersTheOrganizationDomainWithItsImplementation()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddSingleton(Mock.Of<IConfigurationGatewayProvider>());
        builder.Services.AddLogging();

        new SingleTenantMultitenancyType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();
        OrganizationTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();

        using var services = builder.Services.BuildServiceProvider();
        services.GetRequiredService<IOrganizationConfigurationProvider>().ShouldBeSameAs(services.GetRequiredService<OrganizationConfigurationProvider>());
        services.GetRequiredService<IDomainRecordProvider<OrganizationDomainConfiguration>>().ShouldBeSameAs(services.GetRequiredService<OrganizationConfigurationProvider>());
    }

    private OrganizationDomainConfiguration Written()
        => _writes.OfType<IDataCommandWithInput>().Select(command => command.InputData).OfType<OrganizationDomainConfiguration>().ShouldHaveSingleItem();

    // The rows a read of the keys returns: the organization's domain row, or the implementation row that hangs from it. As in the real tables, the implementation row
    // holds none of the domain row's fields.
    private static List<Dictionary<string, object?>> RowsFor(IDataCommand command)
        => command is IQueryCommand { Filter.Root: { } root } && Asks(root, "TestRootDomainRowId")
            ? [StoredChangeRefusalTests.Row(("RowId", 7), ("TestRootDomainRowId", 7))]
            : [StoredChangeRefusalTests.Row(("Id", AcmeSales), ("RowId", 7))];

    private static bool Asks(IFilterNode node, string column)
        => node is FilterGroup group
            ? group.Nodes.Any(child => Asks(child, column))
            : node is IFilterCondition condition && string.Equals(condition.PropertyName, column, StringComparison.Ordinal);

    // The table answers a read as its filter states: a group by its operator, a condition by the row's value. Every row held is current and not deleted.
    private static bool Meets(IFilterNode node, OrganizationDomainConfiguration row)
    {
        if (node is FilterGroup group)
        {
            return group.Operator == LogicalOperator.Or
                ? group.Nodes.Any(child => Meets(child, row))
                : group.Nodes.All(child => Meets(child, row));
        }

        var condition = (IFilterCondition)node;
        var column = typeof(OrganizationDomainConfiguration).GetProperty(condition.PropertyName);
        return column is null || Equals(condition.Value, column.GetValue(row));
    }
}
