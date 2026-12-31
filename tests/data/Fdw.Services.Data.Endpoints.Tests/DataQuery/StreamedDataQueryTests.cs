using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests.DataQuery;

/// <summary>
/// A caller no page limit applies to is answered from one open query when the data set streams, under the same gate, filters, order and declared
/// fields as pages, so the cost grows with the rows and not with their square.
/// </summary>
public sealed class StreamedDataQueryTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task EveryRowComesFromOneOpenQueryAndNoPageIsRead()
    {
        var rows = new StreamedRows(StreamedRows.Batch("Ada", "Alan"), StreamedRows.Batch("Barbara"));
        var gateway = rows.Gateway();

        var stream = (await Open(gateway, new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull();
        var read = await Rows(stream);

        read.Select(row => row["Name"]).ShouldBe(new[] { "Ada", "Alan", "Barbara" });
        read.ShouldAllBe(row => !row.ContainsKey("SSN"));
        stream.Columns.Select(column => column.Name).ShouldBe(new[] { "Name", "Salary" });
        stream.RowCount.ShouldBe(3);
        stream.Complete.ShouldBeTrue();
        rows.TimesClosed.ShouldBe(1);
        Pages(gateway, Times.Never());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheOneQueryCarriesTheCallersSortEndingOnTheKeyAndBeginsWhereTheCallerAsks()
    {
        var gateway = new StreamedRows(StreamedRows.Batch("Ada", "Alan"), StreamedRows.Batch("Barbara")).Gateway();
        var request = new DataQueryRequest { DataSetName = "People", Skip = 2, Sort = [new QuerySort { Field = "Salary", Direction = "Descending" }] };

        var read = await Rows((await Open(gateway, request)).ShouldHaveSucceeded().ShouldNotBeNull());

        read.Select(row => row["Name"]).ShouldBe(new[] { "Barbara" });
        var command = Asked(gateway).ShouldNotBeNull();
        command.Paging.ShouldNotBeNull().Skip.ShouldBe(2);
        command.Ordering.ShouldNotBeNull().OrderedFields.Select(field => field.PropertyName).ShouldBe(new[] { "Salary", "Name" });
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheRoutesScopeFilterIsPartOfTheOneQuery()
    {
        var gateway = new StreamedRows(StreamedRows.Batch("Ada")).Gateway();
        var scope = new QueryFilterNode { Field = "Salary", Operator = "GreaterThan", Value = Json("10") };
        var request = new DataQueryRequest { DataSetName = "People", Filter = new QueryFilterNode { Field = "Name", Operator = "Equal", Value = Json("\"Ada\"") } };

        var people = DataSetQueryTests.People();
        people.Fields[0].IsFilterable = true;
        people.Fields[0].DatumTypeId = DatumTypes.Categorical.Id;
        people.Fields[1].DatumTypeId = DatumTypes.Measure.Id;

        var opened = await Open(gateway, request, _ => Task.FromResult(Result<QueryFilterNode?>.Succeeded(scope)), people);
        await Rows(opened.ShouldHaveSucceeded().ShouldNotBeNull());

        FilterNodeKinds.Conditions(Asked(gateway).ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldNotBeNull())
            .Select(condition => condition.PropertyName).ShouldBe(new[] { "Salary", "Name" }, ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AFilterTheDataSetDoesNotAllowIsRefusedBeforeAQueryIsOpened()
    {
        var gateway = new StreamedRows(StreamedRows.Batch("Ada")).Gateway();
        var request = new DataQueryRequest { DataSetName = "People", Filter = new QueryFilterNode { Field = "Salary", Operator = "GreaterThan", Value = Json("10") } };

        var opened = await Open(gateway, request);

        opened.IsSuccess.ShouldBeFalse();
        opened.CurrentMessage.ShouldNotBeNull().ShouldContain("'Salary' is not a field of this data set that can be filtered on");
        Asked(gateway).ShouldBeNull();
        Pages(gateway, Times.Never());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ABatchThatFailsAfterTheFirstCutsTheResponseAndClosesTheQuery()
    {
        var rows = new StreamedRows(
            StreamedRows.Batch("Ada"),
            () => Failure.From(new GenericMessage("the store went away")));
        var stream = (await Open(rows.Gateway(), new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull();

        var thrown = await Should.ThrowAsync<DataQueryStreamException>(() => Rows(stream));

        thrown.RowsWritten.ShouldBe(1);
        stream.Failure.IsSuccess.ShouldBeFalse();
        stream.Complete.ShouldBeFalse();
        rows.TimesClosed.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ABatchThatIsNotThereCutsTheResponseAndIsNotTheEndOfTheRows()
    {
        var rows = new StreamedRows(StreamedRows.Batch("Ada"), () => Result<IReadOnlyList<Dictionary<string, object?>>>.NoValue());
        var stream = (await Open(rows.Gateway(), new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull();

        await Should.ThrowAsync<DataQueryStreamException>(() => Rows(stream));

        stream.Complete.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ASourceThatThrowsWhileItIsReadIsAFailureThatHoldsNoneOfItsWords()
    {
        var rows = new StreamedRows(StreamedRows.Batch("Ada"), () => throw new TimeoutException("sql01 did not answer"));
        var stream = (await Open(rows.Gateway(), new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull();

        await Should.ThrowAsync<DataQueryStreamException>(() => Rows(stream));

        var message = stream.Failure.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("stopped answering");
        message.ShouldNotContain("sql01");
        rows.TimesClosed.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AStreamThatDoesNotStartIsClosedAndTheRowsAreReadInPages()
    {
        var rows = new StreamedRows(() => throw new TimeoutException("the sort took too long"));
        var gateway = rows.Gateway("Ada");

        var read = await Rows((await Open(gateway, new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull());

        read.Select(row => row["Name"]).ShouldBe(new[] { "Ada" });
        rows.TimesClosed.ShouldBe(1);
        Pages(gateway, Times.Once());
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ADataSetThatDoesNotStreamIsReadInPages()
    {
        var gateway = DataSetQueryTests.Gateway([DataSetQueryTests.Row(("Name", "Ada"))]);
        gateway.As<IDataSetStreamGateway>()
            .Setup(g => g.OpenRowBatches(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetRowBatches?>.NoValue());

        var read = await Rows((await Open(gateway, new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull());

        read.Select(row => row["Name"]).ShouldBe(new[] { "Ada" });
        Pages(gateway, Times.Once());
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AStreamNobodyReadsIsClosedWhenItIsDisposed()
    {
        var rows = new StreamedRows(StreamedRows.Batch("Ada"));
        var stream = (await Open(rows.Gateway(), new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull();

        await stream.DisposeAsync();

        rows.TimesClosed.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AQueryWithNoRowIsAnsweredWholeAndNoPageIsRead()
    {
        var gateway = new StreamedRows().Gateway();

        var stream = (await Open(gateway, new DataQueryRequest { DataSetName = "People" })).ShouldHaveSucceeded().ShouldNotBeNull();
        (await Rows(stream)).ShouldBeEmpty();

        stream.Complete.ShouldBeTrue();
        stream.Columns.Count.ShouldBe(2);
        Pages(gateway, Times.Never());
    }

    // Without a key no order identifies a row, so a read that was given up could not go on at the right one.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ADataSetWithNoKeyIsReadWholeAsBeforeAndNotStreamed()
    {
        var gateway = new StreamedRows(StreamedRows.Batch("streamed")).Gateway("paged");
        var people = DataSetQueryTests.People();
        people.Fields[0].IsKey = false;

        var read = await Rows((await Open(gateway, new DataQueryRequest { DataSetName = "People" }, dataSet: people)).ShouldHaveSucceeded().ShouldNotBeNull());

        read.Select(row => row["Name"]).ShouldBe(new[] { "paged" });
        Asked(gateway).ShouldBeNull();
    }

    // A graph builds its whole set for any page of it, so a page per batch ran the graph once per batch.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AGraphDataSetIsRunOnceHoweverManyBatchesItsRowsWouldMake()
    {
        var gateway = DataSetQueryTests.Gateway([.. Enumerable.Range(0, 5).Select(i => DataSetQueryTests.Row(("Name", $"n{i}")))]);
        var graph = new GraphDataSetConfiguration { Name = "People", Implementation = GraphDataSetConfiguration.ImplementationName, Fields = DataSetQueryTests.People().Fields };

        var opened = await DataQueryStream.Open(
            new DataSetQuery(DataSetQueryTests.Provider(gateway), NullLogger<DataSetQuery>.Instance), graph, new DataQueryRequest { DataSetName = "People" }, 2, 100,
            DataSetQuery.Unscoped, NullLogger<StreamedDataQueryTests>.Instance, TestContext.Current.CancellationToken);
        var read = await Rows(opened.ShouldHaveSucceeded().ShouldNotBeNull());

        read.Count.ShouldBe(5);
        Pages(gateway, Times.Once());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AnExportComesFromOneOpenQueryInKeyOrder()
    {
        var rows = new StreamedRows(StreamedRows.Batch("Ada", "Alan"), StreamedRows.Batch("Barbara"));
        var gateway = rows.Gateway();
        using var source = DataSetRecordSource.Open(
            new DataSetQuery(DataSetQueryTests.Provider(gateway), NullLogger<DataSetQuery>.Instance), DataSetQueryTests.People(), 2, 100, NullLogger<StreamedDataQueryTests>.Instance).ShouldHaveSucceeded().ShouldNotBeNull();

        var names = new List<object?>();
        await foreach (var record in source.Read(TestContext.Current.CancellationToken))
        {
            var read = record.ShouldHaveSucceeded();
            read.FieldCount.ShouldBe(2);
            names.Add(read["Name"]);
        }

        names.ShouldBe(new object?[] { "Ada", "Alan", "Barbara" });
        Asked(gateway).ShouldNotBeNull().Ordering.ShouldNotBeNull().OrderedFields.Select(field => field.PropertyName).ShouldBe(new[] { "Name" });
        rows.TimesClosed.ShouldBe(1);
        Pages(gateway, Times.Never());
    }

    private static Task<Result<DataQueryStream>> Open(
        Mock<IDataGateway> gateway, DataQueryRequest request, Func<CancellationToken, Task<Result<QueryFilterNode?>>>? scope = null,
        SimpleDataSetConfiguration? dataSet = null)
        => DataQueryStream.Open(
            new DataSetQuery(DataSetQueryTests.Provider(gateway), NullLogger<DataSetQuery>.Instance), dataSet ?? DataSetQueryTests.People(), request, 2, 100,
            scope ?? DataSetQuery.Unscoped, NullLogger<StreamedDataQueryTests>.Instance, TestContext.Current.CancellationToken);

    private static async Task<List<IReadOnlyDictionary<string, object?>>> Rows(DataQueryStream stream)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in stream.Rows)
            rows.Add(row);

        return rows;
    }

    private static IQueryCommand? Asked(Mock<IDataGateway> gateway) => gateway.Invocations
        .Where(invocation => string.Equals(invocation.Method.Name, nameof(IDataSetStreamGateway.OpenRowBatches), StringComparison.Ordinal))
        .Select(invocation => (IQueryCommand)invocation.Arguments[0]).SingleOrDefault();

    private static void Pages(Mock<IDataGateway> gateway, Times times) => gateway.Verify(
        g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()), times);

    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
