using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Commands.Data.Tests;

/// <summary>
/// The route a database connection gives an insert (FDW-1152): serial SQL up to the connection's MaxSerialInsert rows, the bulk
/// mode above it, and no reroute at all for a command where bulk does nothing.
/// </summary>
public sealed class InsertRoutingTests
{
    private sealed record Row(int Id);

    private static InsertCommand<Row> Rows(int count) => new(Enumerable.Range(1, count).Select(i => new Row(i)).ToList());

    [Theory]
    [InlineData(999, 1000, false)]
    [InlineData(1000, 1000, false)]
    [InlineData(1001, 1000, true)]
    [InlineData(1, 0, true)]
    [InlineData(0, 1000, false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnInsertTakesTheBulkRouteOnlyAboveTheLimit(int rows, int maxSerialInsert, bool reroutes)
    {
        Rows(rows).ReroutesToBulk(maxSerialInsert).ShouldBe(reroutes);
    }

    [Theory]
    [InlineData(5, 0)]
    [InlineData(1001, 1000)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnInsertThatAsksForColumnsBackNeverTakesTheBulkRoute(int rows, int maxSerialInsert)
    {
        var command = new InsertCommand<Row>(Enumerable.Range(1, rows).Select(i => new Row(i)).ToList()) { ReturnColumns = ["RowId"] };

        command.ReroutesToBulk(maxSerialInsert).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void AnInsertThatListsNoColumnsBackStillTakesTheBulkRouteAboveTheLimit()
    {
        new InsertCommand<Row>(Enumerable.Range(1, 5).Select(i => new Row(i)).ToList()) { ReturnColumns = [] }.ReroutesToBulk(2).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnInsertThatStaysSerialNeverTakesTheBulkRouteAndNeitherDoItsBatches()
    {
        var command = new InsertCommand<Row>(Enumerable.Range(1, 250).Select(i => new Row(i)).ToList()) { StaysSerial = true };

        var batches = command.InBatchesOf(100).Cast<InsertCommand<Row>>().ToList();

        command.ReroutesToBulk(0).ShouldBeFalse();
        batches.ShouldAllBe(batch => !batch.ReroutesToBulk(0));
        batches.Select(batch => batch.Data.Count()).ShouldBe([100, 100, 50]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ALazySequenceIsReadOnceAndCountedBeforeTheRouteIsChosen()
    {
        var reads = 0;
        IEnumerable<Row> Lazy()
        {
            reads++;
            for (var i = 0; i < 5; i++)
                yield return new Row(i);
        }

        var command = new InsertCommand<Row>(Lazy());

        command.ReroutesToBulk(4).ShouldBeTrue();
        command.ReroutesToBulk(5).ShouldBeFalse();
        command.Data.Count().ShouldBe(5);
        reads.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void OneRowIsAnInsertOfOneRowThatStaysSerial()
    {
        var command = new InsertCommand<Row>(new Row(7));

        command.Data.Count().ShouldBe(1);
        command.Data.Single().Id.ShouldBe(7);
        command.ReroutesToBulk(1000).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ACommandWhereBulkDoesNothingNeverReroutes()
    {
        new QueryCommand<Row>().ShouldBeAssignableTo<IDatabaseConnectionCommand>().ShouldNotBeNull().ReroutesToBulk(0).ShouldBeFalse();
        new DeleteCommand().ShouldBeAssignableTo<IDatabaseConnectionCommand>().ShouldNotBeNull().ReroutesToBulk(0).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void TheRowsATranslatorReadsAreTheRowsTheRouteWasChosenOn()
    {
        var command = new InsertCommand<Row>(Enumerable.Range(1, 3).Select(i => new Row(i)));

        command.ShouldBeAssignableTo<IDataCommandWithInput>().ShouldNotBeNull().InputData
            .ShouldNotBeNull()
            .ShouldBeAssignableTo<IReadOnlyCollection<Row>>().ShouldNotBeNull()
            .Count.ShouldBe(3);
    }
}
