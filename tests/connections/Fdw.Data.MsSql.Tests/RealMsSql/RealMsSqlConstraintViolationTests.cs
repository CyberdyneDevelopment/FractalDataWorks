using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Connections.MsSql.ErrorHandlers;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The message for a row a constraint refuses, from a real SQL Server in every language it has (FDW-10588).</summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlConstraintViolationTests(RealMsSqlFixture fixture) : IClassFixture<RealMsSqlFixture>
{
    [Theory]
    [InlineData("INSERT INTO {line} (Id, OrderId, ParentId, Amount) VALUES (9, 1, NULL, -1)", "MSSQL-90004", "CK_Line_Amount")]
    [InlineData("UPDATE {line} SET Amount = -1 WHERE Id = 1", "MSSQL-90004", "CK_Line_Amount")]
    [InlineData("INSERT INTO {line} (Id, OrderId, ParentId, Amount) VALUES (9, 99, NULL, 1)", "MSSQL-40000", null)]
    [InlineData("UPDATE {line} SET OrderId = 99 WHERE Id = 1", "MSSQL-40000", null)]
    [InlineData("DELETE FROM {order} WHERE Id = 1", "MSSQL-40000", null)]
    [InlineData("INSERT INTO {line} (Id, OrderId, ParentId, Amount) VALUES (9, 1, 99, 1)", "MSSQL-40000", null)]
    [InlineData("DELETE FROM {line} WHERE Id = 1", "MSSQL-40000", null)]
    public async Task ACheckAndAForeignKeyAreToldApartInEveryLanguageOfTheServer(string statement, string code, string? constraint)
    {
        fixture.RequireDatabase();
        var order = $"[{fixture.Schema}].[{fixture.Unique("Order")}]";
        var line = $"[{fixture.Schema}].[{fixture.Unique("The CHECK of a line")}]";
        var languages = (await fixture.Rows("SELECT alias FROM sys.syslanguages")).ConvertAll(row => (string)row["alias"]!);

        var sql = statement.Replace("{line}", line, StringComparison.Ordinal).Replace("{order}", order, StringComparison.Ordinal);

        // The tables live in a transaction that is never committed, so they are gone when the test ends.
        await using var connection = await fixture.Open();
        await using var transaction = connection.BeginTransaction();
        await Run(transaction,
            $"SET XACT_ABORT OFF; CREATE TABLE {order} (Id int NOT NULL PRIMARY KEY); "
            + $"CREATE TABLE {line} (Id int NOT NULL PRIMARY KEY, OrderId int NOT NULL CONSTRAINT FK_Line_CHECK REFERENCES {order} (Id), "
            + $"ParentId int NULL CONSTRAINT FK_Line_Parent REFERENCES {line} (Id), Amount int NOT NULL CONSTRAINT CK_Line_Amount CHECK (Amount > 0)); "
            + $"INSERT INTO {order} (Id) VALUES (1); INSERT INTO {line} (Id, OrderId, ParentId, Amount) VALUES (1, 1, NULL, 1), (2, 1, 1, 1);");

        var wrong = new List<string>();
        foreach (var language in languages)
        {
            await Run(transaction, $"SET LANGUAGE [{language}]");
            var refused = await Should.ThrowAsync<SqlException>(() => Run(transaction, sql));
            refused.Number.ShouldBe(547);

            var message = SqlErrorHandlers.FailureMessages(NullLogger.Instance, refused, statement).Single();
            if (!string.Equals(message.Code, code, StringComparison.Ordinal)
                || (constraint is not null && !message.Message.Contains(constraint, StringComparison.Ordinal)))
            {
                wrong.Add($"{language}: {message.Code} {message.Message}");
            }
        }

        languages.Count.ShouldBeGreaterThan(20);
        wrong.ShouldBeEmpty();
    }

    private static async Task Run(SqlTransaction transaction, string sql)
    {
        await using var command = new SqlCommand(sql, transaction.Connection, transaction);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
