using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Tests.Steps;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-8148: a domain query may filter on its records' own description. The provider base replaces each such condition, at any depth of the filter, with the condition
/// the descriptions service writes for its declared description type, so the page is read in one query. A provider that declares no description refuses the query, and
/// a condition the descriptions service refuses fails the page; neither reads the store.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class DescriptionFilterTests
{
    private readonly List<IDataCommand> _sent = [];
    private readonly Mock<IDescriptionQueries> _descriptions = new();

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFilterOnTheDescriptionIsAnsweredByTheDescriptionsServicesConditionInTheSameQuery()
    {
        var written = new RelatedRowsFilter { TargetContainerName = "Description", KeyConditions = [("Id", "ThingId")] };
        DomainSearch? asked = null;
        _descriptions
            .Setup(q => q.Describing(nameof(DomainConfiguration.Id), "PagedMember", It.IsAny<DomainSearch>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, DomainSearch, CancellationToken>((_, _, search, _) => asked = search)
            .ReturnsAsync(GenericResult<IFilterNode>.Success(written));
        var name = new FilterCondition { PropertyName = nameof(DomainConfiguration.Name), Operator = FilterOperators.ByName("Equal"), Value = "alpha" };

        var page = await Described().Get(
            Filtered(new FilterGroup { Operator = LogicalOperator.Or, Nodes = [name, Described("ledger", "StartsWith")] }), TestContext.Current.CancellationToken);

        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        var root = Asked().ShouldBeOfType<FilterGroup>();
        root.Operator.ShouldBe(LogicalOperator.Or);
        root.Nodes.ShouldBe(new IFilterNode[] { name, written });
        asked.ShouldNotBeNull().Text.ShouldBe("ledger");
        asked.Match.Name.ShouldBe("StartsWith");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AProviderThatDeclaresNoDescriptionRefusesAFilterOnItAndReadsNothing()
    {
        var page = await new UndescribedMemberConfigurationProvider(Gateways()).Get(Filtered(Described("ledger", "Contains")), TestContext.Current.CancellationToken);

        page.IsFailure.ShouldBeTrue();
        page.Messages[^1].Code.ShouldBe("SERVICES-21084");
        _sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AConditionTheDescriptionsServiceRefusesFailsThePageAndReadsNothing()
    {
        _descriptions
            .Setup(q => q.Describing(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DomainSearch>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IFilterNode>.Failure(new GenericMessage("compared another way")));

        var page = await Described().Get(
            Filtered(Described("ledger", "EndsWith")), TestContext.Current.CancellationToken);

        page.IsFailure.ShouldBeTrue();
        _sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AFilterWithNoDescriptionConditionAsksNothingOfTheDescriptionsService()
    {
        var name = new FilterCondition { PropertyName = nameof(DomainConfiguration.Name), Operator = FilterOperators.ByName("Equal"), Value = "alpha" };

        var page = await Described().Get(Filtered(name), TestContext.Current.CancellationToken);

        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        Asked().ShouldBe(name);
    }

    // The provider that declares its description, with one implementation provider registered, as the list search tests build it.
    private PagedMemberConfigurationProvider Described()
    {
        var provider = new PagedMemberConfigurationProvider(Gateways(), _descriptions.Object);
        provider.Register("Plain", new Mock<IImplementationConfigurationProvider<IPagedMemberConfiguration>>().Object).IsSuccess.ShouldBeTrue();
        return provider;
    }

    // The caller's filter in the one query sent. The base ANDs its version conditions (current, not deleted) before it, so a query can narrow what is current and never
    // reach a retired or deleted row (ConfigurationCommandBase.Get); the caller's filter is the group's last node.
    private IFilterNode Asked()
    {
        var root = _sent.OfType<IQueryCommand>().Single().Filter!.Root.ShouldBeOfType<FilterGroup>();
        root.Operator.ShouldBe(LogicalOperator.And);
        root.Nodes.Count.ShouldBe(3);
        root.Nodes[0].ShouldBeOfType<FilterCondition>().PropertyName.ShouldBe("IsCurrent");
        root.Nodes[1].ShouldBeOfType<FilterCondition>().PropertyName.ShouldBe("IsDeleted");
        return root.Nodes[2];
    }

    private static OwnDescriptionFilter Described(string text, string match) => new(new DomainSearch(text, FilterOperators.ByName(match)));

    private static DomainQuery Filtered(IFilterNode root) => new(new FilterExpression { Root = root }, null, 0, 10, false, null);

    // A store of one path holding the domain table, keyed by its Id; every read it answers is noted and answered with no rows.
    private IConfigurationGatewayProvider Gateways()
    {
        var key = new Mock<IContainerKey>();
        var keyField = new Mock<IContainerKeyField>();
        var idField = new Mock<IDataField>();
        idField.SetupGet(f => f.Name).Returns(nameof(DomainConfiguration.Id));
        keyField.SetupGet(k => k.LocalField).Returns(idField.Object);
        key.SetupGet(k => k.KeyFields).Returns([keyField.Object]);
        var table = new Mock<IDataContainer>();
        table.SetupGet(c => c.Name).Returns(MemberPageStore.TableName);
        table.SetupGet(c => c.Keys).Returns([key.Object]);
        IReadOnlyList<IDataContainer> containers = [table.Object];

        var path = new Mock<IDataNodePath>();
        path.SetupGet(p => p.Containers).Returns(containers);
        path.Setup(p => p.Container(It.IsAny<string>())).Returns((string name) => containers.FirstOrDefault(c => string.Equals(c.Name, name, System.StringComparison.Ordinal)) is { } found
            ? GenericResult<IDataContainer>.Success(found)
            : GenericResult<IDataContainer>.Failure(new GenericMessage($"no container {name}")));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(MemberPageStore.StoreName);
        store.SetupGet(s => s.Paths).Returns([path.Object]);
        store.Setup(s => s.Path(MemberPageStore.SchemaName)).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([store.Object]);
        gateway
            .Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _sent.Add(command))
            .ReturnsAsync(GenericResult<IEnumerable<DomainConfiguration>>.Success([]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(100);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        return gateways.Object;
    }
}
