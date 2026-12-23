using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-9992: a domain whose record carries a slug is read by one search that matches the name or the slug, a text that finds two members is refused, and a write
/// matches the name only.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class NameOrSlugReadTests
{
    private static readonly Guid North = Guid.Parse("99920000-0000-0000-0000-000000000001");
    private static readonly Guid South = Guid.Parse("99920000-0000-0000-0000-000000000002");

    [Theory]
    [InlineData("North Region")]
    [InlineData("north-region")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AMemberIsFoundByItsNameAndByItsSlug(string text)
    {
        var store = new SluggedStore(Record(North, "North Region", "north-region"), Record(South, "South Region", "south-region"));

        var read = await store.Provider.Get(text, TestContext.Current.CancellationToken);
        var has = await store.Provider.Has(text, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(North);
        has.IsSuccess.ShouldBeTrue(has.CurrentMessage);
        has.Value.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ATextNoMemberAnswersToFindsNothing()
    {
        var store = new SluggedStore(Record(North, "North Region", "north-region"));

        var read = await store.Provider.Get("west-region", TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATextThatIsOneMembersNameAndAnothersSlugIsRefusedAndNeitherIsPicked()
    {
        var store = new SluggedStore(Record(North, "region", "north-region"), Record(South, "South Region", "region"));

        var read = await store.Provider.Get("region", TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Code.ShouldNotBeNull().Name.ShouldBe("ConfigurationNameAmbiguous");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task AMemberWhoseNameIsAlsoItsSlugIsOneMember()
    {
        var store = new SluggedStore(Record(North, "north", "north"));

        var read = await store.Provider.Get("north", TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(North);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteByASlugDeletesNothing()
    {
        var store = new SluggedStore(Record(North, "North Region", "north-region"));

        var deleted = await store.Provider.Delete("north-region", TestContext.Current.CancellationToken);

        deleted.IsFailure.ShouldBeTrue();
        deleted.Messages[^1].Code.ShouldBe("SERVICES-31060");
        store.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveUnderANameThatIsAnothersSlugDoesNotLandOnThatMember()
    {
        var store = new SluggedStore(Record(North, "North Region", "north-region"));

        var saved = await store.Provider.Save(new TestSluggedConfig { Slug = "another" }, "TestDual", "Default", "north-region", TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        store.DomainReads.ShouldNotBeEmpty();
        store.DomainReads.SelectMany(ConditionsOf).ShouldNotContain(condition => condition.PropertyName == "Slug");
        store.Writes.OfType<IConfigurationRetireCommand>().ShouldBeEmpty();
        var written = store.Writes.OfType<IDataCommandWithInput>().Select(command => command.InputData).OfType<SluggedDomainRecord>().ShouldHaveSingleItem();
        written.Id.ShouldNotBe(North);
        written.Name.ShouldBe("north-region");
        written.Slug.ShouldBe("another");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void ADomainWithNoSlugIsReadByItsNameOnly()
    {
        var find = new DomainConfigurationCommand<DomainConfiguration>("Workspace").Find("PlatformConfiguration", "ws", "north");

        ConditionsOf(find).Select(condition => condition.PropertyName).ShouldBe(["Name", "IsCurrent", "IsDeleted"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheSearchReadsCurrentRowsOnlyWhicheverOfTheTwoMatched()
    {
        var find = new DomainConfigurationCommand<SluggedDomainRecord>("Organization").Find("PlatformConfiguration", "tenant", "north");

        var root = find.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        root.Operator.ShouldBe(LogicalOperator.And);
        var either = root.Nodes.OfType<FilterGroup>().ShouldHaveSingleItem();
        either.Operator.ShouldBe(LogicalOperator.Or);
        either.Nodes.OfType<IFilterCondition>().Select(condition => condition.PropertyName).ShouldBe(["Name", "Slug"]);
        root.Nodes.OfType<IFilterCondition>().Select(condition => condition.PropertyName).ShouldBe(["IsCurrent", "IsDeleted"]);
    }

    private static SluggedDomainRecord Record(Guid id, string name, string slug)
        => new() { Id = id, Name = name, Slug = slug, Domain = "TestDual", Implementation = "Default" };

    private static IEnumerable<IFilterCondition> ConditionsOf(IDataCommand command)
        => command is IQueryCommand { Filter.Root: { } root } ? Conditions(root) : [];

    private static IEnumerable<IFilterCondition> Conditions(IFilterNode node)
    {
        if (node is IFilterCondition condition) return [condition];
        return node is FilterGroup group ? group.Nodes.SelectMany(Conditions) : [];
    }

    // A store that answers the domain table's reads as the filter states: a group by its operator, and a condition on the id, the name or the slug by the row's value.
    private sealed class SluggedStore
    {
        public SluggedStore(params SluggedDomainRecord[] records)
        {
            var gateway = new Mock<IConfigurationGateway>();
            gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(true, "TestSluggedConfig")]);
            gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => GenericResult<IDataGatewayTransaction>.Success(new RecordingTransaction(gateway.Object)));
            gateway.Setup(g => g.Execute<IEnumerable<SluggedDomainRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => DomainReads.Add(command))
                .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<SluggedDomainRecord>>.Success(
                    records.Where(record => command is not IQueryCommand { Filter.Root: { } root } || Meets(root, record)).ToList()));
            gateway.Setup(g => g.Execute<IEnumerable<TestSluggedConfig>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => GenericResult<IEnumerable<TestSluggedConfig>>.Success([new TestSluggedConfig()]));
            // The rows a whole read is composed from, as a store holds them: each domain row by its Id with its own row id, and each implementation row by the row id
            // of the domain row it hangs from. Any other read answers one row.
            gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                    RowsFor(command, records)));
            gateway.Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => Writes.Add(command))
                .ReturnsAsync(() => GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], StoredChangeRefusalTests.Row(("RowId", 8)))));
            var gateways = new Mock<IConfigurationGatewayProvider>();
            gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
            gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
            Provider = new SluggedDomainProvider(gateways.Object);
            var registered = Provider.Register("Default", new SluggedImplementationProvider(gateways.Object));
            registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        }

        public SluggedDomainProvider Provider { get; }

        private static List<Dictionary<string, object?>> RowsFor(IDataCommand command, SluggedDomainRecord[] records)
        {
            var conditions = ConditionsOf(command).ToList();
            if (conditions.Find(condition => string.Equals(condition.PropertyName, "Id", StringComparison.Ordinal))?.Value is IEnumerable<object> ids)
            {
                var asked = ids.ToHashSet();
                return [.. records.Select((record, index) => (record, index)).Where(held => asked.Contains(held.record.Id))
                    .Select(held => StoredChangeRefusalTests.Row(("Id", held.record.Id), ("RowId", RowIdOf(held.index))))];
            }

            if (conditions.Find(condition => string.Equals(condition.PropertyName, "TestRootDomainRowId", StringComparison.Ordinal))?.Value is IEnumerable<object> owners)
            {
                return [.. owners.Select(owner => Convert.ToInt32(owner, CultureInfo.InvariantCulture)).Select(owner => (owner, record: records[owner - RowIdOf(0)]))
                    .Select(held => StoredChangeRefusalTests.Row(
                        ("RowId", 100 + held.owner), ("TestRootDomainRowId", held.owner), ("Id", held.record.Id), ("Name", held.record.Name),
                        ("Domain", held.record.Domain), ("Implementation", held.record.Implementation), ("Slug", held.record.Slug)))];
            }

            return [StoredChangeRefusalTests.Row(("RowId", 7))];
        }

        private static int RowIdOf(int index) => 7 + index;

        public List<IDataCommand> DomainReads { get; } = [];

        public List<IDataCommand> Writes { get; } = [];

        private static bool Meets(IFilterNode node, SluggedDomainRecord record)
        {
            if (node is FilterGroup group)
            {
                return group.Operator == LogicalOperator.Or
                    ? group.Nodes.Any(child => Meets(child, record))
                    : group.Nodes.All(child => Meets(child, record));
            }

            var condition = (IFilterCondition)node;
            if (string.Equals(condition.PropertyName, "Id", StringComparison.Ordinal)) return Equals(condition.Value, record.Id);
            if (string.Equals(condition.PropertyName, "Name", StringComparison.Ordinal)) return Equals(condition.Value, record.Name);

            // Every record held is current, so the version flags are met.
            return !string.Equals(condition.PropertyName, "Slug", StringComparison.Ordinal) || Equals(condition.Value, record.Slug);
        }
    }
}
