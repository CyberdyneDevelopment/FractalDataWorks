using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using static Fdw.Data.MsSql.Tests.RealMsSql.RealMsSqlSupport;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// The current-row read of a versioned table against a real SQL Server (FDW-9273): the read is written with the boolean as a literal, so the filtered unique index
/// declared for <c>IsCurrent = 1</c> serves it and it locks the one row it wants. A write that holds another row of the same table does not stop it.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlCurrentRowReadTests(RealMsSqlFixture fixture) : IClassFixture<RealMsSqlFixture>
{
    private const int Stores = 2000;

    private static readonly TestContainers.Column[] Columns =
    [
        new("RowId", true), new("Id"), new("Name"), new("IsCurrent"), new("IsDeleted"),
    ];

    // The shape of every versioned table of the configuration database: the clustered key RowId, an index on Id, one on IsCurrent, and the unique index of the current
    // row of an Id, filtered to IsCurrent = 1.
    private async Task<string> CreateVersionedTable(Guid readId, Guid heldId)
    {
        var table = fixture.Unique("Versioned");
        await fixture.Exec(
            $"CREATE TABLE [{fixture.Schema}].[{table}] (RowId int IDENTITY(1,1) CONSTRAINT [PK_{table}] PRIMARY KEY CLUSTERED, Id uniqueidentifier NOT NULL, "
            + "Name nvarchar(40) NOT NULL, IsCurrent bit NOT NULL, IsDeleted bit NOT NULL); "
            + $"CREATE INDEX [IX_{table}_Id] ON [{fixture.Schema}].[{table}](Id); "
            + $"CREATE INDEX [IX_{table}_IsCurrent] ON [{fixture.Schema}].[{table}](IsCurrent); "
            + $"CREATE UNIQUE INDEX [UX_{table}_Id_Current] ON [{fixture.Schema}].[{table}](Id) WHERE IsCurrent = 1; "
            + $"INSERT INTO [{fixture.Schema}].[{table}] (Id, Name, IsCurrent, IsDeleted) VALUES ('{readId}', N'read', 1, 0), ('{heldId}', N'held', 1, 0); "
            + $"INSERT INTO [{fixture.Schema}].[{table}] (Id, Name, IsCurrent, IsDeleted) SELECT TOP ({Stores}) NEWID(), N'other', 1, 0 FROM sys.all_objects a CROSS JOIN sys.all_objects b;");
        return table;
    }

    [Fact]
    public async Task TheCurrentRowOfOneIdIsReadWhileAnotherIdsCurrentRowIsHeldByAWrite()
    {
        fixture.RequireDatabase();
        var (readId, heldId) = (Guid.NewGuid(), Guid.NewGuid());
        var table = await CreateVersionedTable(readId, heldId);
        var container = Container(fixture, table, Columns);
        var command = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = readId },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = new EqualOperator(), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = new EqualOperator(), Value = false },
                    ],
                },
            },
        };
        var translated = await Translate(command, container.Object, TestContext.Current.CancellationToken);
        translated.IsSuccess.ShouldBeTrue($"translation failed: {translated.Code?.Name}");

        await using var writer = await fixture.Open();
        await using var write = writer.BeginTransaction();
        await using (var hold = new SqlCommand(
            $"UPDATE [{fixture.Schema}].[{table}] SET Name = N'held again' WHERE Id = '{heldId}' AND IsCurrent = 1", writer, write))
        {
            (await hold.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        }

        await using var reader = await fixture.Open();
        await using (var limit = new SqlCommand("SET LOCK_TIMEOUT 1000", reader))
            await limit.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        translated.HasSucceeded(out var translatedCommand).ShouldBeTrue();
        var read = translatedCommand.ShouldNotBeNull();
        read.Connection = reader;
        await using var rows = await read.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var names = new List<string>();
        while (await rows.ReadAsync(TestContext.Current.CancellationToken))
            names.Add((string)rows["Name"]);

        names.ShouldBe(["read"]);
        await write.RollbackAsync(TestContext.Current.CancellationToken);
    }
}
