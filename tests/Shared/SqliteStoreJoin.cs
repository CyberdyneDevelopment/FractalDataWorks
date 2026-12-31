using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Sqlite;
using Fdw.Results;
using Fdw.Services.Connections.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Tests.Shared;

/// <summary>
/// The store's side of a join key comparison (FDW-8053): two one-column tables in a SQLite database of its own, read by the inner join a pushed
/// read sends, as the SQLite translator writes it. SQLite compares text by exact character unless a column states a collation; other stores
/// answer by their own collation. One file, linked into each test project that needs it.
/// </summary>
internal static class SqliteStoreJoin
{
    /// <summary>Counts the rows the store returns for the join of a left key with a right key.</summary>
    /// <param name="leftType">The left key column's declared type.</param>
    /// <param name="leftKey">The left row's key.</param>
    /// <param name="rightType">The right key column's declared type.</param>
    /// <param name="rightKey">The right row's key.</param>
    /// <returns>One when the store matches the two keys, otherwise zero.</returns>
    public static async Task<int> Matches(string leftType, object leftKey, string rightType, object rightKey)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await Execute(connection, $"CREATE TABLE lefts (LeftKey {leftType}); CREATE TABLE rights (RightKey {rightType});", null);
        await Execute(connection, "INSERT INTO lefts (LeftKey) VALUES ($key);", leftKey);
        await Execute(connection, "INSERT INTO rights (RightKey) VALUES ($key);", rightKey);

        var join = new QueryCommand<object>
        {
            Joins = [new JoinExpression { TargetContainerName = "rights", JoinType = "Inner", JoinConditions = [("LeftKey", "RightKey")] }],
        };
        var translated = await new SqliteQueryTranslator().Translate(join, Lefts(), NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);
        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);

        await using var command = translated.ShouldHaveSucceeded();
        command.Connection = connection;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = 0;
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            rows++;
        return rows;
    }

    private static async Task Execute(SqliteConnection connection, string statement, object? key)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        if (key is not null)
            command.Parameters.AddWithValue("$key", key);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static IStorageContainer Lefts()
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns("LeftKey");
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns([field.Object]);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([field.Object]);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns("lefts");
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>(StringComparer.Ordinal));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        container.Setup(c => c.ReferencingKeys).Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        var storage = container.As<IStorageContainer>();
        storage.Setup(c => c.Name).Returns("lefts");
        storage.Setup(c => c.Path).Returns(new SqliteDatabasePath("lefts"));
        return storage.Object;
    }
}
