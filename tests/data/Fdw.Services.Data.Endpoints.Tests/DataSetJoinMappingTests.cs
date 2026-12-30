using System.Linq;
using Fdw.Services.Data.Clients.Models;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>A request's joins are saved with their column pairs in the order the request lists them (FDW-6808).</summary>
public sealed class DataSetJoinMappingTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    public void EveryColumnPairIsMappedInTheOrderTheRequestListsIt()
    {
        var mapped = DataSetQueryHelper.MapJoins(
        [
            new DataSetJoinPayload
            {
                LeftSource = "Orders",
                RightSource = "Customers",
                JoinType = "Left",
                Columns =
                [
                    new DataSetJoinColumnPayload { LeftField = "CustomerId", RightField = "Id" },
                    new DataSetJoinColumnPayload { LeftField = "Region", RightField = "Region" },
                ],
            },
        ]);

        var join = mapped.ShouldHaveSingleItem();
        join.LeftSourceName.ShouldBe("Orders");
        join.RightSourceName.ShouldBe("Customers");
        join.Columns.Select(c => (c.Ordinal, c.LeftFieldName, c.RightFieldName)).ShouldBe([(0, "CustomerId", "Id"), (1, "Region", "Region")]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    public void AJoinThatListsNoColumnPairIsMappedWithNone()
    {
        DataSetQueryHelper.MapJoins([new DataSetJoinPayload { LeftSource = "Orders", RightSource = "Dates", JoinType = "Cross" }])
            .ShouldHaveSingleItem().Columns.ShouldBeEmpty();
    }
}
