using System;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.DataStores;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// An abstract data store (FDW-8723) is planned with no connection: its type says so, nothing builds it, and every reader of its connection is refused by
/// name, while a store of a real type that has lost its connection is still a broken row.
/// </summary>
public sealed class AbstractDataStoreTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void TheAbstractStoreTypeDeclaresItselfAbstractAndHoldsEveryContainerType()
    {
        var type = DataStoreTypes.ByName(AbstractDataStoreType.OptionName);

        type.IsAbstract.ShouldBeTrue();
        type.ContainerTypeNames.ShouldBe([.. System.Linq.Enumerable.Select(ContainerTypes.All(), container => container.Name)], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void TheRefusalCodesAreDataTwentyOneFourFiftyOneAndFortyOneFourFifty()
    {
        DataServiceResultCodes.ByName("DataStoreNotConnected").Code.ShouldBe("DATA-21451");
        DataServiceResultCodes.ByName("DataStoreAlreadyConnected").Code.ShouldBe("DATA-41450");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public async Task BuildingAnAbstractStoreIsRefusedByNameAndBuildsNothing()
    {
        var builder = DataStoreTypes.ByName(AbstractDataStoreType.OptionName).SupplyBuilder(NullLogger.Instance);

        var configured = builder.Configure(new DataStoreImplementationConfiguration { Name = "Plan", Implementation = AbstractDataStoreType.OptionName });
        var built = await builder.Build(TestContext.Current.CancellationToken);

        configured.IsFailure.ShouldBeTrue();
        configured.Code.ShouldBeOfType<DataStoreNotConnectedCode>();
        built.IsFailure.ShouldBeTrue();
        built.Code.ShouldBeOfType<DataStoreNotConnectedCode>();
        built.CurrentMessage.ShouldNotBeNull().ShouldContain("Plan");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void AnAbstractStoresConnectionIsRefusedByNameBeforeAnythingIsLookedUp()
    {
        var reached = DataStoreConnection.Of("Plan", null, AbstractDataStoreType.OptionName, NullLogger<AbstractDataStoreTests>.Instance);

        reached.IsFailure.ShouldBeTrue();
        reached.Code.ShouldBeOfType<DataStoreNotConnectedCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void ARealStoreWithNoConnectionIsABrokenRowNotAnAbstractOne()
    {
        var reached = DataStoreConnection.Of("Orders", null, "NoSuchStoreType", NullLogger<AbstractDataStoreTests>.Instance);

        reached.IsFailure.ShouldBeTrue();
        reached.Code.ShouldNotBeOfType<DataStoreNotConnectedCode>();
        reached.CurrentMessage.ShouldNotBeNull().ShouldContain("has no ConnectionId");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void AStoreWithAConnectionIsReachedThroughIt()
    {
        var connectionId = Guid.NewGuid();

        var reached = DataStoreConnection.Of("Orders", connectionId, "NoSuchStoreType", NullLogger<AbstractDataStoreTests>.Instance);

        reached.IsSuccess.ShouldBeTrue();
        reached.ShouldHaveSucceeded().ShouldBe(connectionId);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void ShowingAnAbstractStoreStatesNoConnectionAndIsNotARefusal()
    {
        var stated = DataStoreConnection.Stated("Plan", null, AbstractDataStoreType.OptionName, NullLogger<AbstractDataStoreTests>.Instance);

        stated.IsNone.ShouldBeTrue(stated.CurrentMessage);
    }
}
