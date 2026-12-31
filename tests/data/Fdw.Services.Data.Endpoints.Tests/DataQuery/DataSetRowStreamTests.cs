using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests.DataQuery;

/// <summary>
/// How long one query of a streamed read stays open: a query of a database can hold locks until its last row is taken, so the caller's pace must not
/// decide it. A query that has been open for the longest time is closed, and a new one goes on at the row reached.
/// </summary>
public sealed class DataSetRowStreamTests
{
    private static readonly string[] Names = ["n0", "n1", "n2", "n3", "n4", "n5", "n6"];

    private readonly List<int> _openedAt = [];
    private readonly List<StreamedRows> _queries = [];
    private int _opensAllowed = int.MaxValue;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AQueryClosedAfterEveryBatchHandsOutEveryRowOnce()
    {
        await using var stream = await Start(TimeSpan.Zero, database: true, skip: 1);

        (await Rest(stream)).ShouldBe(Names[1..]);

        _openedAt.ShouldBe([1, 3, 5, 7]);
        _queries.ShouldAllBe(query => query.TimesClosed == 1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACallerWhoTakesNoRowsDoesNotKeepTheQueryOpen()
    {
        await using var stream = await Start(TimeSpan.FromMilliseconds(50), database: true);

        for (var waited = 0; waited < 500 && _queries[0].TimesClosed == 0; waited++)
            await Task.Delay(20, TestContext.Current.CancellationToken);

        _queries.ShouldHaveSingleItem().TimesClosed.ShouldBe(1);
        (await Rest(stream)).ShouldBe(Names);
        _openedAt[..2].ShouldBe([0, 2]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASourceThatIsNoDatabaseIsReadOnceFromItsFirstRow()
    {
        await using var stream = await Start(TimeSpan.Zero, database: false, skip: 3);

        (await Rest(stream)).ShouldBe(Names[3..]);

        _openedAt.ShouldBe([3]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARefusalOfTheNextQueryEndsTheReadAsAFailure()
    {
        _opensAllowed = 1;
        await using var stream = await Start(TimeSpan.Zero, database: true);

        var next = await stream.Next(TestContext.Current.CancellationToken);

        next.IsSuccess.ShouldBeFalse();
        next.CurrentMessage.ShouldNotBeNull().ShouldContain("no longer allowed");
        (await stream.Next(TestContext.Current.CancellationToken)).IsNone.ShouldBeTrue();
    }

    private async Task<DataSetRowStream> Start(TimeSpan longestOpen, bool database, int skip = 0)
    {
        var started = await DataSetRowStream.Start(
            (from, _) => Task.FromResult(Open(from, database)),
            new DataSetRowStream.Reading("People", [new DataQueryColumnDto { Name = "Name" }], skip, longestOpen),
            NullLogger<DataSetRowStream>.Instance,
            TestContext.Current.CancellationToken);
        return started.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private Result<IDataSetRowBatches?> Open(int from, bool database)
    {
        if (_openedAt.Count == _opensAllowed)
            return Failure.From(new GenericMessage("no longer allowed"));

        _openedAt.Add(from);
        _queries.Add(new StreamedRows([.. Names.Skip(database ? from : 0).Chunk(2).Select(names => StreamedRows.Batch(names))]) { Continues = database });
        return Result<IDataSetRowBatches?>.Succeeded(_queries[^1]);
    }

    private static async Task<List<object?>> Rest(DataSetRowStream stream)
    {
        var names = new List<object?>();
        var rows = stream.First;
        while (rows is not null)
        {
            names.AddRange(rows.Select(row => row["Name"]));
            var next = await stream.Next(TestContext.Current.CancellationToken);
            next.HasSucceeded(out rows).ShouldBeTrue(next.CurrentMessage);
        }

        return names;
    }
}
