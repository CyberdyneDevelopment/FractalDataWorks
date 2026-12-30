using Fdw.Services.Connections;
using Fdw.Services.Data.Configuration;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// A data store says whether lineage maps draw it. A store is drawn until someone says otherwise, a request that leaves the setting out of a create draws it, and the
/// store's read states it.
/// </summary>
public sealed class DataStoreShowInLineageTests
{
    [Fact]
    public void AStoreIsDrawnUntilSomeoneSaysOtherwise()
    {
        new DataStoreImplementationConfiguration().ShowInLineage.ShouldBeTrue();
        new DataStoreDomainConfiguration().ShowInLineage.ShouldBeTrue();
        new CreateDataStoreRequest().ShowInLineage.ShouldBeTrue();
    }

    [Fact]
    public void AnUpdateThatLeavesItOutSaysNothing()
    {
        new UpdateDataStoreRequest().ShowInLineage.ShouldBeNull();
    }

    [Fact]
    public void TheStoresReadStatesIt()
    {
        var store = new DataStoreImplementationConfiguration { Name = "LogDb", Implementation = "MsSql", ShowInLineage = false };

        DataStoreDetailMapping.Of(store, _ => new DataStorePathResponse()).ShowInLineage.ShouldBeFalse();
    }
}
