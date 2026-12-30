using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Flow;
using Fdw.Tests.Shared;
using static Fdw.Services.Etl.Tests.Flow.FlowTestKit;

namespace Fdw.Services.Etl.Tests.JoinKeys;

/// <summary>
/// How a Graph's merge join and lookup compare keys against the same join in a store (FDW-8053): each test runs one inner join
/// of one row with one row both ways and states the two answers side by side, one for a row matched and zero for none.
/// </summary>
public sealed class JoinKeyComparisonTests
{
    [Theory]
    [Trait("Category", "Etl.FDW8053")]
    [InlineData("an int key and a long key", true, "INT", 1, "BIGINT", 1L, 1, 1)]
    [InlineData("text that differs only in case, the server ignoring case", true, "TEXT", "abc", "TEXT", "ABC", 1, 0)]
    [InlineData("text that differs only in case, the server matching case", false, "TEXT", "abc", "TEXT", "ABC", 0, 0)]
    [InlineData("the same text, the server matching case", false, "TEXT", "abc", "TEXT", "abc", 1, 1)]
    public async Task AMergeJoinAndAStoreJoinOfTheSameKeys(
        string keys, bool ignoresCase, string leftType, object leftKey, string rightType, object rightKey, int inMemory, int inStore)
    {
        var (sink, rows) = Sink("dst");
        var graph = Graph(
            [
                FromRows("left", Fields(("Key", leftKey))),
                FromRows("right", Fields(("Key", rightKey))),
                new FlowMergeJoin("join", ["Key"], ["Key"], JoinKinds.ByName("Inner"), "r_", batchSize: 2, ignoreCase: ignoresCase),
                sink,
            ],
            [Link("left", "join", input: "left"), Link("right", "join", input: "right"), Link("join", "dst")]);

        var result = await new FlowExecutor().Run(graph, Options(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        (rows.Count, await SqliteStoreJoin.Matches(leftType, leftKey, rightType, rightKey)).ShouldBe((inMemory, inStore), keys);
    }

    [Theory]
    [Trait("Category", "Etl.FDW8053")]
    [InlineData("an int key and a long key", true, "INT", 1, "BIGINT", 1L, 1, 1)]
    [InlineData("text that differs only in case, the server ignoring case", true, "TEXT", "abc", "TEXT", "ABC", 1, 0)]
    [InlineData("text that differs only in case, the server matching case", false, "TEXT", "abc", "TEXT", "ABC", 0, 0)]
    [InlineData("the same text, the server matching case", false, "TEXT", "abc", "TEXT", "abc", 1, 1)]
    public async Task ALookupAndAStoreJoinOfTheSameKeys(
        string keys, bool ignoresCase, string leftType, object leftKey, string rightType, object rightKey, int inMemory, int inStore)
    {
        var (matched, rows) = Sink("dst");
        var (unmatched, _) = Sink("none");
        var graph = Graph(
            [
                FromRows("input", Fields(("Key", leftKey))),
                FromRows("reference", Fields(("Key", rightKey), ("Name", "Ada"))),
                new FlowLookup("lookup", ["Key"], ["Key"], [FlowFieldMap.From("Found", "Name")], FlowUnmatched.SendTo("nomatch"), batchSize: 2, ignoreCase: ignoresCase),
                matched,
                unmatched,
            ],
            [
                Link("input", "lookup", input: "input"),
                Link("reference", "lookup", input: "reference"),
                Link("lookup", "dst"),
                Link("lookup", "none", output: "nomatch"),
            ]);

        var result = await new FlowExecutor().Run(graph, Options(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        (rows.Count, await SqliteStoreJoin.Matches(leftType, leftKey, rightType, rightKey)).ShouldBe((inMemory, inStore), keys);
    }
}
