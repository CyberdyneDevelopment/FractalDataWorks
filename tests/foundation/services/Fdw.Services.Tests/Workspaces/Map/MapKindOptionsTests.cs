using System;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces.Map;

/// <summary>FDW-4404: the map's kinds are a collection, so a kind the map does not hold is refused and never answered as another kind.</summary>
[Collection(nameof(ServicesTestCollection))]
public class MapKindOptionsTests
{
    private static readonly Guid SomeId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Theory]
    [InlineData(MapKinds.DataSet)]
    [InlineData(MapKinds.DataStore)]
    [InlineData(MapKinds.Pipeline)]
    [InlineData(MapKinds.Container)]
    [InlineData(MapKinds.DataSetField)]
    [InlineData(MapKinds.Connection)]
    [InlineData(MapKinds.QualityRule)]
    [InlineData(MapKinds.Schedule)]
    public void EveryKindTheMapNamesHasAnOptionThatMakesTheNodeIdTheOldWay(string kind)
    {
        var option = MapKindOptions.ByName(kind);

        ReferenceEquals(option, MapKindOptions.NotFound).ShouldBeFalse();
        option.Name.ShouldBe(kind);
        option.NodeId(SomeId).ShouldBe(MapNodeIds.Other(kind, SomeId));
    }

    [Fact]
    public void TheNodeIdOfTheKindsTheSearchWalksIsTheOneTheOldSwitchBuilt()
    {
        MapKindOptions.ByName(MapKinds.DataSet).NodeId(SomeId).ShouldBe(MapNodeIds.DataSet(SomeId));
        MapKindOptions.ByName(MapKinds.DataStore).NodeId(SomeId).ShouldBe(MapNodeIds.DataStore(SomeId));
        MapKindOptions.ByName(MapKinds.Pipeline).NodeId(SomeId).ShouldBe(MapNodeIds.Pipeline(SomeId));
    }

    [Fact]
    public async Task AKindNoOptionHoldsIsRefusedNotAnsweredWithAnotherKindsCount()
    {
        var counted = await UnreadTables().Count("Workspace", NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsFailure.ShouldBeTrue();
        counted.Code!.Name.ShouldBe("MapKindUnknown");
    }

    [Fact]
    public async Task AKindThatHasNoDomainTableAnswersTheCodedRefusal()
    {
        var counted = await UnreadTables().Count(MapKinds.Container, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsFailure.ShouldBeTrue();
        counted.Code!.Name.ShouldBe("MapSearchUnavailable");
    }

    // Domain lists neither test may read: a strict stand-in fails any call.
    private static MapKindCounts UnreadTables()
        => new(new MapCountProviders(
            Unread<DomainConfiguration>(), Unread<DataStoreDomainConfiguration>(), Unread<DomainConfiguration>(),
            Unread<ConnectionDomainConfiguration>(), Unread<DomainConfiguration>(), Unread<DomainConfiguration>()));

    private static IDomainRecordProvider<TDomain> Unread<TDomain>()
        where TDomain : DomainConfiguration
        => new Mock<IDomainRecordProvider<TDomain>>(MockBehavior.Strict).Object;
}
