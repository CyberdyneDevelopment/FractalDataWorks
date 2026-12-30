using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.RowQuery;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using IDataField = Fdw.Data.Abstractions.IDataField;

namespace Fdw.Services.Data.Tests.JoinKeys;

/// <summary>
/// How a join's keys compare in memory and in a store (FDW-8053): each test runs one inner join of one row with one row both ways and states
/// the two answers side by side, one for a row matched and zero for none. Equal numbers match in both. Whether text that differs only in case
/// matches in memory is the server's choice; the store's answer is its own collation's.
/// </summary>
public sealed class JoinKeyComparisonTests
{
    [Theory]
    [Trait("Category", "DataSets.FDW8053")]
    [InlineData("an int key and a long key", true, "INT", 1, "BIGINT", 1L, 1, 1)]
    [InlineData("a tinyint key and an int key", true, "TINYINT", (byte)1, "INT", 1, 1, 1)]
    [InlineData("an int key and a real key", true, "INT", 1, "REAL", 1d, 1, 1)]
    [InlineData("numbers that differ", true, "INT", 1, "BIGINT", 2L, 0, 0)]
    [InlineData("text that differs only in case, the server ignoring case", true, "TEXT", "abc", "TEXT", "ABC", 1, 0)]
    [InlineData("text that differs only in case, the server matching case", false, "TEXT", "abc", "TEXT", "ABC", 0, 0)]
    [InlineData("the same text, the server matching case", false, "TEXT", "abc", "TEXT", "abc", 1, 1)]
    [InlineData("equal numbers, the server matching case", false, "INT", 1, "BIGINT", 1L, 1, 1)]
    public async Task AFederatedJoinAndAStoreJoinOfTheSameKeys(
        string keys, bool ignoresCase, string leftType, object leftKey, string rightType, object rightKey, int inMemory, int inStore)
    {
        var context = FederatedDataSetTypeTests.Context(
            [
                FederatedDataSetTypeTests.Source("Orders", "Order", ("Key", "k")),
                FederatedDataSetTypeTests.Source("Customers", "Customer", ("Key", "k")),
            ],
            new DataSetJoinConfiguration
            {
                LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Inner", Ordinal = 1,
                Columns = [new DataSetJoinColumnConfiguration { LeftFieldName = "Key", RightFieldName = "Key" }],
            },
            new FederatedDataSetTypeTests.Records(FederatedDataSetTypeTests.Schema("k"), [[leftKey]]),
            new FederatedDataSetTypeTests.Records(FederatedDataSetTypeTests.Schema("k"), [[rightKey]]),
            ignoresCase);

        var federated = await FederatedDataSetTypeTests.Run(context);

        federated.HasSucceeded(out var federatedValue).ShouldBeTrue(federated.CurrentMessage);
        (federatedValue.ShouldNotBeNull().Count(), await SqliteStoreJoin.Matches(leftType, leftKey, rightType, rightKey))
            .ShouldBe((inMemory, inStore), keys);
    }

    [Theory]
    [Trait("Category", "DataSets.FDW8053")]
    [InlineData("an int key and a long key", true, "INT", 1, "BIGINT", 1L, 1, 1)]
    [InlineData("a tinyint key and an int key", true, "TINYINT", (byte)1, "INT", 1, 1, 1)]
    [InlineData("text that differs only in case, the server ignoring case", true, "TEXT", "abc", "TEXT", "ABC", 1, 0)]
    [InlineData("text that differs only in case, the server matching case", false, "TEXT", "abc", "TEXT", "ABC", 0, 0)]
    [InlineData("the same text, the server matching case", false, "TEXT", "abc", "TEXT", "abc", 1, 1)]
    public async Task ARowStoreJoinAndAStoreJoinOfTheSameKeys(
        string keys, bool ignoresCase, string leftType, object leftKey, string rightType, object rightKey, int inMemory, int inStore)
    {
        var rights = new[] { Row("RightKey", rightKey) };

        var rowStore = await RecordQueryEvaluator.Evaluate(
            [Row("LeftKey", leftKey)], Container("lefts", "LeftKey"), filter: null,
            joins: [new JoinExpression { TargetContainerName = "rights", JoinType = "INNER", JoinConditions = [("LeftKey", "RightKey")] }],
            loadJoinedRows: (_, _) => Task.FromResult<Result<JoinedRowsResult>>(
                Result<JoinedRowsResult>.Succeeded(new JoinedRowsResult(Container("rights", "RightKey"), rights))),
            joinPolicy: FederatedDataSetTypeTests.Joins(ignoresCase),
            logger: NullLogger<JoinKeyComparisonTests>.Instance,
            cancellationToken: TestContext.Current.CancellationToken);

        rowStore.HasSucceeded(out var rowStoreValue).ShouldBeTrue(rowStore.CurrentMessage);
        (rowStoreValue.ShouldNotBeNull().Count, await SqliteStoreJoin.Matches(leftType, leftKey, rightType, rightKey))
            .ShouldBe((inMemory, inStore), keys);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW8053")]
    public async Task AFederatedJoinFailsWhenTheServersChoiceCannotBeRead()
    {
        var context = FederatedDataSetTypeTests.Context(
            [
                FederatedDataSetTypeTests.Source("Orders", "Order", ("Key", "k")),
                FederatedDataSetTypeTests.Source("Customers", "Customer", ("Key", "k")),
            ],
            new DataSetJoinConfiguration
            {
                LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Inner", Ordinal = 1,
                Columns = [new DataSetJoinColumnConfiguration { LeftFieldName = "Key", RightFieldName = "Key" }],
            },
            new FederatedDataSetTypeTests.Records(FederatedDataSetTypeTests.Schema("k"), [["abc"]]),
            new FederatedDataSetTypeTests.Records(FederatedDataSetTypeTests.Schema("k"), [["ABC"]]),
            joinsIgnoreCase: null);

        var federated = await FederatedDataSetTypeTests.Run(context);

        federated.IsFailure.ShouldBeTrue();
    }

    private static Dictionary<string, object?> Row(string column, object key) =>
        new Dictionary<string, object?>(StringComparer.Ordinal) { [column] = key };

    private static IDataContainer Container(string name, string column)
    {
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Nodes).Returns([Mock.Of<IDataField>(field => field.Name == column && field.IsNullable)]);
        return container.Object;
    }
}
