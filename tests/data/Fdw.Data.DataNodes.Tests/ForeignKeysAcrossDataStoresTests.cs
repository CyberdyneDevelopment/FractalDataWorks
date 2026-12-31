using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Builders;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.DataNodes.Tests;

/// <summary>
/// FDW-9967, FDW-9984: a foreign key finds the container that holds the key it cites by id, in another data store on the same connection, in both directions, and in no
/// store of another connection.
/// </summary>
public sealed class ForeignKeysAcrossDataStoresTests
{
    private static readonly Guid Connection = Guid.Parse("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid OtherConnection = Guid.Parse("cccccccc-0000-0000-0000-000000000002");
    private static readonly Guid RegionKey = Guid.Parse("dddddddd-0000-0000-0000-000000000001");

    private static DataStoreImplementationConfiguration Store(string name, Guid connection, string schema, DataContainerConfiguration container) => new()
    {
        ConnectionId = connection,
        Id = Guid.NewGuid(),
        Name = name,
        Paths = [new DataPathConfiguration { Id = Guid.NewGuid(), Name = schema, PathValue = schema, Containers = [container] }],
    };

    private static DataContainerConfiguration Region(Guid? keyId = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Region",
        TypeId = "Endpoint",
        Fields = [new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }],
        Keys =
        [
            new DataContainerKeyConfiguration
            {
                Id = keyId ?? RegionKey, Name = "Surrogate_Region", TypeId = "Surrogate",
                KeyFields = [new DataContainerKeyFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }],
            },
        ],
    };

    private static DataContainerConfiguration Orders(Guid? referencedKeyId = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Orders",
        TypeId = "Endpoint",
        Fields =
        [
            new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 },
            new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "RegionId", Ordinal = 1 },
        ],
        Keys =
        [
            new DataContainerKeyConfiguration
            {
                Id = Guid.NewGuid(), Name = "FK_Orders_Region", TypeId = "Foreign",
                ReferencedKeyId = referencedKeyId ?? RegionKey,
                KeyFields = [new DataContainerKeyFieldConfiguration { Id = Guid.NewGuid(), Name = "RegionId", Ordinal = 0 }],
            },
        ],
    };

    private static async Task<Result<IDataStore>> Build(
        DataStoreImplementationConfiguration own, params DataStoreImplementationConfiguration[] others)
    {
        var builder = new GenericDataStoreBuilder(FormatTypes.NotFound);
        builder.Configure(own).IsSuccess.ShouldBeTrue();
        builder.DeclareSiblings([.. others]);
        return await builder.Build(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AKeyResolvesToTheContainerOfAnotherDataStoreOnTheConnection()
    {
        var built = await Build(Store("Sales", Connection, "sales", Orders()), Store("Reference", Connection, "ref", Region()));

        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);
        var key = built.ShouldHaveSucceeded().Path("sales").ShouldHaveSucceeded().Container("Orders").ShouldHaveSucceeded().Keys.Single();
        key.ReferencedContainer.ShouldNotBeNull().Name.ShouldBe("Region");
        key.ReferencedContainer!.Parent.Store.Name.ShouldBe("Reference");
        key.KeyFields.Single().ReferencedField.ShouldNotBeNull().Name.ShouldBe("Id");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AKeyOfAContainerOnAnotherConnectionIsNotFoundAndTheBuildIsRefused()
    {
        var built = await Build(Store("Sales", Connection, "sales", Orders()), Store("Reference", OtherConnection, "ref", Region()));

        built.IsFailure.ShouldBeTrue();
        built.CurrentMessage.ShouldNotBeNull().ShouldContain(RegionKey.ToString());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AContainerListsTheKeysOfAnotherDataStoreThatReferenceIt()
    {
        var built = await Build(Store("Reference", Connection, "ref", Region()), Store("Sales", Connection, "sales", Orders()));

        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);
        var referencing = built.ShouldHaveSucceeded().Path("ref").ShouldHaveSucceeded().Container("Region").ShouldHaveSucceeded().ReferencingKeys;
        referencing.IsSuccess.ShouldBeTrue(referencing.CurrentMessage);
        var binding = referencing.ShouldHaveSucceeded().Single();
        binding.Key.KeyName.ShouldBe("FK_Orders_Region");
        binding.Owner.Name.ShouldBe("Orders");
        binding.Owner.Parent.Store.Name.ShouldBe("Sales");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChildTwoOtherDataStoresBothHoldIsListedOnce()
    {
        var built = await Build(
            Store("Reference", Connection, "ref", Region()),
            Store("Sales", Connection, "sales", Orders()),
            Store("Finance", Connection, "sales", Orders()));

        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);
        built.ShouldHaveSucceeded().Path("ref").ShouldHaveSucceeded().Container("Region").ShouldHaveSucceeded().ReferencingKeys.ShouldHaveSucceeded().Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATableTwoOtherDataStoresBothHoldIsOneReference()
    {
        var built = await Build(
            Store("Sales", Connection, "sales", Orders()),
            Store("Geography", Connection, "ref", Region()),
            Store("Reference", Connection, "ref", Region()));

        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);
        built.ShouldHaveSucceeded().Path("sales").ShouldHaveSucceeded().Container("Orders").ShouldHaveSucceeded().Keys.Single().ReferencedContainer.ShouldNotBeNull().Name.ShouldBe("Region");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TwoTablesOfTheSameNameAreToldApartByTheIdOfTheKeyTheForeignKeyCites()
    {
        var built = await Build(
            Store("Sales", Connection, "sales", Orders()),
            Store("Geography", Connection, "geo", Region(Guid.Parse("dddddddd-0000-0000-0000-000000000002"))),
            Store("Reference", Connection, "ref", Region()));

        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);
        built.ShouldHaveSucceeded().Path("sales").ShouldHaveSucceeded().Container("Orders").ShouldHaveSucceeded().Keys.Single().ReferencedContainer.ShouldNotBeNull().Parent.Store.Name.ShouldBe("Reference");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AForeignKeyThatCitesAKeyNoStoreHoldsRefusesTheBuild()
    {
        var built = await Build(Store("Sales", Connection, "sales", Orders(Guid.Parse("dddddddd-0000-0000-0000-0000000000ff"))), Store("Reference", Connection, "ref", Region()));

        built.IsFailure.ShouldBeTrue();
        built.CurrentMessage.ShouldNotBeNull().ShouldContain("dddddddd-0000-0000-0000-0000000000ff");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AForeignKeyThatCitesNoKeyRefusesTheBuild()
    {
        var orders = Orders();
        orders.Keys[0].ReferencedKeyId = null;

        var built = await Build(Store("Sales", Connection, "sales", orders), Store("Reference", Connection, "ref", Region()));

        built.IsFailure.ShouldBeTrue();
        built.CurrentMessage.ShouldNotBeNull().ShouldContain("FK_Orders_Region");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheProviderReadsTheOtherDataStoresOfTheConnectionForAJoinedContainer()
    {
        var sales = Store("Sales", Connection, "sales", new DataContainerConfiguration
        {
            Id = Guid.NewGuid(), Name = "Orders", TypeId = "Endpoint", Fields = [new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }],
        });
        var reference = Store("Reference", Connection, "ref", Region());
        var elsewhere = Store("Elsewhere", OtherConnection, "ref", Region());
        var configurations = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        configurations
            .Setup(p => p.Get("Sales", ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(sales));
        configurations
            .Setup(p => p.Get(reference.Id, ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(reference));
        configurations
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([sales, reference, elsewhere]));
        var selector = new Mock<IDataStoreBuilderSelector>();
        selector
            .Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(() => Result<IDataStoreBuilder>.Succeeded(new GenericDataStoreBuilder(FormatTypes.NotFound)));

        var result = await new ConfiguredDataStoreProvider(null, configurations.Object, selector.Object)
            .Get("Sales", "sales", "Orders", ["Region"], TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var siblings = result.ShouldHaveSucceeded().Parent.Store.ShouldBeAssignableTo<ISiblingDataStores>().ShouldNotBeNull().Siblings;
        siblings.Select(store => store.Name).ShouldBe(["Reference"]);
        siblings.Single().Path("ref").ShouldHaveSucceeded().Container("Region").IsSuccess.ShouldBeTrue();
    }

    // The list of the connection's stores holds "Gone", and its own read, which comes after, answers what is given.
    private static ConfiguredDataStoreProvider ProviderWhoseOtherStoreAnswers(Result<IDataStoreImplementationConfiguration> gone)
    {
        var sales = Store("Sales", Connection, "sales", new DataContainerConfiguration
        {
            Id = Guid.NewGuid(), Name = "Orders", TypeId = "Endpoint", Fields = [new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }],
        });
        var reference = Store("Reference", Connection, "ref", Region());
        var listed = Store("Gone", Connection, "gone", Region(Guid.NewGuid()));
        var configurations = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        configurations
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([sales, listed, reference]));

        // The store asked for is read by its name, the others of the connection by their Ids.
        configurations.Setup(p => p.Get("Sales", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(sales));
        configurations
            .Setup(p => p.Get("Sales", ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(sales));
        foreach (var (id, answer) in new[]
                 {
                     (reference.Id, Result<IDataStoreImplementationConfiguration>.Succeeded(reference)),
                     (listed.Id, gone),
                 })
        {
            configurations
                .Setup(p => p.Get(id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
                .ReturnsAsync(answer);
            configurations
                .Setup(p => p.Get(id, ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
                .ReturnsAsync(answer);
        }

        var selector = new Mock<IDataStoreBuilderSelector>();
        selector
            .Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(() => Result<IDataStoreBuilder>.Succeeded(new GenericDataStoreBuilder(FormatTypes.NotFound)));
        return new ConfiguredDataStoreProvider(null, configurations.Object, selector.Object);
    }

    private static Result<IDataStoreImplementationConfiguration> Missing() =>
        Failure.From(ConfiguredDataStoreProviderLog<ForeignKeysAcrossDataStoresTests>.StoreNotFound(NullLogger<ForeignKeysAcrossDataStoresTests>.Instance, "Gone"));

    // Why both: a read of a row that is not there answers a missing-store failure or none, and either one is a store that is gone.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AContainerIsReadWhenAnotherDataStoreOfTheConnectionIsDeletedMeanwhile(bool answersNone)
    {
        var result = await ProviderWhoseOtherStoreAnswers(answersNone ? Result<IDataStoreImplementationConfiguration>.NoValue() : Missing())
            .Get("Sales", "sales", "Orders", ["Region"], TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.ShouldHaveSucceeded().Parent.Store.ShouldBeAssignableTo<ISiblingDataStores>().ShouldNotBeNull().Siblings.Select(store => store.Name).ShouldBe(["Reference"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWholeDataStoreIsReadWhenAnotherOfTheConnectionIsDeletedMeanwhile()
    {
        var result = await ProviderWhoseOtherStoreAnswers(Missing()).Get("Sales", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.ShouldHaveSucceeded().ShouldBeAssignableTo<ISiblingDataStores>().ShouldNotBeNull().Siblings.Select(store => store.Name).ShouldBe(["Reference"]);
    }

    // FDW-10803: the others of a connection are read for their keys. The strict mock refuses a read of them with descriptions.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheOtherDataStoresOfTheConnectionAreReadWithoutDescriptions()
    {
        var sales = Store("Sales", Connection, "sales", Region(Guid.NewGuid()));
        var reference = Store("Reference", Connection, "ref", Region());
        var configurations = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>(MockBehavior.Strict);
        configurations
            .Setup(p => p.Get("Sales", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(sales));
        configurations
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([sales, reference]));
        configurations
            .Setup(p => p.Get(reference.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(reference));
        var selector = new Mock<IDataStoreBuilderSelector>();
        selector
            .Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(() => Result<IDataStoreBuilder>.Succeeded(new GenericDataStoreBuilder(FormatTypes.NotFound)));

        var result = await new ConfiguredDataStoreProvider(null, configurations.Object, selector.Object).Get("Sales", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.ShouldHaveSucceeded().ShouldBeAssignableTo<ISiblingDataStores>().ShouldNotBeNull().Siblings.Select(store => store.Name).ShouldBe(["Reference"]);
    }

    // FDW-10875: a caller can see two stores of one name, its own and the platform's. Each is read by its Id; a read by the name is refused.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TwoOtherDataStoresOfTheConnectionWithOneNameAreBothRead(bool whole)
    {
        var sales = Store("Sales", Connection, "sales", new DataContainerConfiguration
        {
            Id = Guid.NewGuid(), Name = "Orders", TypeId = "Endpoint", Fields = [new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }],
        });
        IDataStoreImplementationConfiguration[] namesakes = [Store("Reference", Connection, "ref", Region()), Store("Reference", Connection, "own", Region(Guid.NewGuid()))];
        var configurations = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>(MockBehavior.Strict);
        configurations.Setup(p => p.Get("Sales", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(sales));
        configurations
            .Setup(p => p.Get("Sales", ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(sales));
        configurations
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([sales, .. namesakes]));
        foreach (var namesake in namesakes)
        {
            configurations
                .Setup(p => p.Get(namesake.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(namesake));
            configurations
                .Setup(p => p.Get(namesake.Id, ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(namesake));
        }

        var selector = new Mock<IDataStoreBuilderSelector>();
        selector
            .Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(() => Result<IDataStoreBuilder>.Succeeded(new GenericDataStoreBuilder(FormatTypes.NotFound)));
        var provider = new ConfiguredDataStoreProvider(null, configurations.Object, selector.Object);

        if (whole)
        {
            var store = await provider.Get("Sales", TestContext.Current.CancellationToken);
            store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        }
        else
        {
            var container = await provider.Get("Sales", "sales", "Orders", ["Region"], TestContext.Current.CancellationToken);
            container.IsSuccess.ShouldBeTrue(container.CurrentMessage);
        }

        foreach (var namesake in namesakes)
            configurations.Invocations.Count(call => call.Arguments[0] is Guid id && id == namesake.Id).ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnotherDataStoreOfTheConnectionThatCannotBeReadStopsTheRead()
    {
        Result<IDataStoreImplementationConfiguration> broken = Failure.From(new Fdw.Messages.GenericMessage("the configuration read broke"));

        var container = await ProviderWhoseOtherStoreAnswers(broken).Get("Sales", "sales", "Orders", ["Region"], TestContext.Current.CancellationToken);
        var store = await ProviderWhoseOtherStoreAnswers(broken).Get("Sales", TestContext.Current.CancellationToken);

        container.IsSuccess.ShouldBeFalse();
        container.CurrentMessage.ShouldNotBeNull().ShouldContain("the configuration read broke");
        store.IsSuccess.ShouldBeFalse();
        store.CurrentMessage.ShouldNotBeNull().ShouldContain("the configuration read broke");
    }
}
