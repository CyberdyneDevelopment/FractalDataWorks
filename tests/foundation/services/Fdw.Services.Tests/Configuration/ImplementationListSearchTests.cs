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
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Tests.Steps;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// A list search finds a thing by the fields an implementation provider declares on its own table (FDW-8168): the domain query gains a condition on that table,
/// joined by the key the table declares that references the domain table, over its current rows. A table declared other than once in the store, or with no such
/// key or more than one, is refused at start and on the search, with its own code. The store and the description service are stood in for.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class ImplementationListSearchTests
{
    private const string ImplementationTable = "ThingConfiguration";
    private const string DomainRowId = "RowId";
    private const string ReferencingField = "ThingRowId";

    private readonly List<IDataCommand> _sent = [];

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASearchFindsTheTextInTheDeclaredFieldsOfTheImplementationTableJoinedByItsDeclaredKey()
    {
        var provider = Provider([Domain(), Implementation(References(Domain()))]);

        var page = await provider.Get(Searching("atlas"), TestContext.Current.CancellationToken);

        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        var related = Nodes(_sent.OfType<IQueryCommand>().Single().Filter!.Root!).OfType<IRelatedRowsFilter>().ShouldHaveSingleItem();
        related.TargetContainerName.ShouldBe(ImplementationTable);
        related.KeyConditions.ShouldBe([(DomainRowId, ReferencingField)]);
        var conditions = Nodes(related.TargetFilter!).OfType<IFilterCondition>().ToList();
        conditions.Where(c => c.Value is "atlas").Select(c => c.PropertyName).ShouldBe(["DisplayName", "Purpose"]);
        conditions.ShouldContain(c => c.PropertyName == "IsCurrent" && Equals(c.Value, true));
        conditions.ShouldContain(c => c.PropertyName == "IsDeleted" && Equals(c.Value, false));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADomainWhoseProvidersDeclareNoImplementationFieldsAddsNoConditionOnAnotherTable()
    {
        var provider = Provider([Domain(), Implementation(References(Domain()))], declares: false);

        var page = await provider.Get(Searching("atlas"), TestContext.Current.CancellationToken);

        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        Nodes(_sent.OfType<IQueryCommand>().Single().Filter!.Root!).OfType<IRelatedRowsFilter>().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AStoreThatDeclaresTheTableAndOneReferencingKeyPassesTheCheckAtStart()
        => Provider([Domain(), Implementation(References(Domain()))]).ImplementationSearchesDeclared().IsSuccess.ShouldBeTrue();

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ATableTheStoreDeclaresOtherThanOnceIsRefusedAtStartAndOnTheSearch(int times)
    {
        var provider = Provider([Domain(), .. Enumerable.Range(0, times).Select(_ => Implementation(References(Domain())))]);

        provider.ImplementationSearchesDeclared().Messages[^1].Code.ShouldBe("SERVICES-61085");
        (await provider.Get(Searching("atlas"), TestContext.Current.CancellationToken)).Messages[^1].Code.ShouldBe("SERVICES-61085");
        _sent.ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ATableWithNoKeyReferencingTheDomainTableOrMoreThanOneIsRefusedAtStartAndOnTheSearch(int keys)
    {
        var provider = Provider([Domain(), Implementation([.. Enumerable.Range(0, keys).Select(_ => References(Domain()))])]);

        provider.ImplementationSearchesDeclared().Messages[^1].Code.ShouldBe("SERVICES-61086");
        (await provider.Get(Searching("atlas"), TestContext.Current.CancellationToken)).Messages[^1].Code.ShouldBe("SERVICES-61086");
        _sent.ShouldBeEmpty();
    }

    private static DomainQuery Searching(string text)
        => new(null, null, 0, 10, false, new DomainSearch(text, FilterOperators.ByName("Contains")));

    private static IEnumerable<IFilterNode> Nodes(IFilterNode node) => node switch
    {
        FilterGroup group => [group, .. group.Nodes.SelectMany(Nodes)],
        _ => [node],
    };

    // A domain provider over a store of one path holding the given containers, with one implementation provider that declares, or does not, the search of
    // its table's display name and purpose. Every read the store answers is noted.
    private PagedMemberConfigurationProvider Provider(IReadOnlyList<IDataContainer> containers, bool declares = true)
    {
        var path = new Mock<IDataNodePath>();
        path.SetupGet(p => p.Containers).Returns(containers);
        path.Setup(p => p.Container(It.IsAny<string>())).Returns((string name) => containers.FirstOrDefault(c => c.Name == name) is { } found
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

        var descriptions = new Mock<IDescriptionQueries>();
        descriptions
            .Setup(q => q.Matching(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<DomainSearch>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IFilterNode>>.Success([]));

        var implementation = new Mock<IImplementationConfigurationProvider<IPagedMemberConfiguration>>();
        if (declares)
        {
            var search = implementation.As<IImplementationListSearch>();
            search.SetupGet(s => s.ContainerName).Returns(ImplementationTable);
            search.SetupGet(s => s.SearchedFields).Returns(["DisplayName", "Purpose"]);
        }

        var provider = new PagedMemberConfigurationProvider(gateways.Object, descriptions.Object);
        provider.Register("Plain", implementation.Object).IsSuccess.ShouldBeTrue();
        return provider;
    }

    // The domain table, keyed by its own Id.
    private static IDataContainer Domain()
    {
        var container = new Mock<IDataContainer>();
        container.SetupGet(c => c.Name).Returns(MemberPageStore.TableName);
        container.SetupGet(c => c.Keys).Returns([Key(nameof(DomainConfiguration.Id), null, null)]);
        return container.Object;
    }

    private static IDataContainer Implementation(params IContainerKey[] keys)
    {
        var container = new Mock<IDataContainer>();
        container.SetupGet(c => c.Name).Returns(ImplementationTable);
        container.SetupGet(c => c.Keys).Returns(keys);
        return container.Object;
    }

    // The implementation table's key that references a domain row by its RowId.
    private static IContainerKey References(IDataContainer domain) => Key(ReferencingField, domain, DomainRowId);

    private static IContainerKey Key(string local, IDataContainer? referenced, string? referencedField)
    {
        var localField = new Mock<IDataField>();
        localField.SetupGet(f => f.Name).Returns(local);
        var keyField = new Mock<IContainerKeyField>();
        keyField.SetupGet(k => k.LocalField).Returns(localField.Object);
        if (referencedField is not null)
        {
            var target = new Mock<IDataField>();
            target.SetupGet(f => f.Name).Returns(referencedField);
            keyField.SetupGet(k => k.ReferencedField).Returns(target.Object);
        }

        var key = new Mock<IContainerKey>();
        key.SetupGet(k => k.ReferencedContainer).Returns(referenced);
        key.SetupGet(k => k.KeyFields).Returns([keyField.Object]);
        return key.Object;
    }
}
