using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using static Fdw.Data.MsSql.Tests.RealMsSql.RealMsSqlSupport;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// The close of a member's rows, the update of a member's row in place (FDW-10448) and the claim of a member, on a real SQL Server, while another write holds
/// another member's current row (FDW-10108). The table's
/// statistics show four retired rows and one current row under a key: with the flag conditions open to the seek, SQL Server then sought on the IsCurrent index and the
/// statement waited on every current row of the table.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlForcedSeekTests(RealMsSqlFixture fixture) : IClassFixture<RealMsSqlFixture>
{
    // SQL Server's number for a statement that names a hint no index satisfies.
    private const int NoIndexToSeekOn = 8622;

    private static readonly TestContainers.Column[] Columns =
    [
        new("RowId", true), new("Id"), new("IsCurrent"), new("IsDeleted"), new("ModifyDate"), new("Name"),
    ];

    private static readonly Guid Written = new("00000001-0000-0000-0000-000000000001");
    private static readonly Guid Held = new("00000002-0000-0000-0000-000000000002");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public Task ACloseOfOneMemberDoesNotWaitOnAnotherMembersRow() => RunsWhileAnotherMemberIsHeld(Close());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public Task AClaimOfOneMemberDoesNotWaitOnAnotherMembersRow() => RunsWhileAnotherMemberIsHeld(Claim());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public Task AnUpdateInPlaceOfOneMemberDoesNotWaitOnAnotherMembersRow() => RunsWhileAnotherMemberIsHeld(UpdateInPlace(Written));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task TwoTransactionsThatUpdateTwoMembersInPlaceBothCommit()
    {
        fixture.RequireDatabase();
        var table = await CreateMembers(plainIndex: true);
        await using var first = await fixture.Open();
        await using var second = await fixture.Open();
        await using var firstUnit = first.BeginTransaction();
        await using var secondUnit = second.BeginTransaction();

        // Each transaction holds its member's row while the other finds its own: a scan by either one waits on the other's row.
        (await RowsOf(UpdateInPlace(Written), table, first, firstUnit)).ShouldBe(1);
        (await RowsOf(UpdateInPlace(Held), table, second, secondUnit)).ShouldBe(1);
        (await RowsOf(UpdateInPlace(Written), table, first, firstUnit)).ShouldBe(1);

        await firstUnit.CommitAsync(TestContext.Current.CancellationToken);
        await secondUnit.CommitAsync(TestContext.Current.CancellationToken);
        await using var read = new SqlCommand($"SELECT COUNT(*) FROM [{fixture.Schema}].[{table}] WHERE IsCurrent = 1 AND Name = N'Renamed'", first);
        (await read.ExecuteScalarAsync(TestContext.Current.CancellationToken)).ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public Task ACloseIsRefusedWhenTheKeyHasOnlyAnIndexOfCurrentRows() => IsRefusedWithoutAPlainIndex(Close());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public Task AClaimIsRefusedWhenTheKeyHasOnlyAnIndexOfCurrentRows() => IsRefusedWithoutAPlainIndex(Claim());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public Task AnUpdateInPlaceIsRefusedWhenTheKeyHasOnlyAnIndexOfCurrentRows() => IsRefusedWithoutAPlainIndex(UpdateInPlace(Written));

    private static DeleteCommand Close() => new()
    {
        Filter = new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("Id", Written), Equal("IsCurrent", true)] } },
        SoftDelete = new SoftDeleteOptions("IsCurrent", SoftDeleteModes.KeyMatches) { FlagValue = false, DeletedAtColumn = "ModifyDate" },
    };

    private static QueryCommand<Dictionary<string, object?>> Claim() => new()
    {
        Filter = new FilterExpression
        {
            Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("Id", Written), Equal("IsCurrent", true), Equal("IsDeleted", false)] },
        },
        ClaimsRows = true,
    };

    private static UpdateCommand<Dictionary<string, object?>> UpdateInPlace(Guid member) => new(Row(("Name", "Renamed")))
    {
        Filter = new FilterExpression
        {
            Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("Id", member), Equal("IsCurrent", true), Equal("IsDeleted", false)] },
        },
        Sets = ["Name"],
        SeeksRows = true,
    };

    private static FilterCondition Equal(string column, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("Equal"), Value = value };

    private async Task RunsWhileAnotherMemberIsHeld(IDataCommand command)
    {
        fixture.RequireDatabase();
        var table = await CreateMembers(plainIndex: true);
        await using var other = await fixture.Open();
        await using var held = other.BeginTransaction();
        await using (var hold = new SqlCommand($"UPDATE [{fixture.Schema}].[{table}] SET IsDeleted = 1 WHERE RowId = (SELECT MAX(RowId) FROM [{fixture.Schema}].[{table}])", other, held))
            (await hold.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(1);

        // A statement that waits on the held row ends with error 1222 after a second.
        (await RowsOf(command, table)).ShouldBe(1);

        await held.RollbackAsync(TestContext.Current.CancellationToken);
    }

    private async Task IsRefusedWithoutAPlainIndex(IDataCommand command)
    {
        fixture.RequireDatabase();
        var table = await CreateMembers(plainIndex: false);

        (await Should.ThrowAsync<SqlException>(() => RowsOf(command, table))).Number.ShouldBe(NoIndexToSeekOn);
    }

    // The indexes of a configuration table, and its statistics taken over one member with four retired rows and a current one. The other members come after.
    private async Task<string> CreateMembers(bool plainIndex)
    {
        var table = fixture.Unique("Member");
        var name = $"[{fixture.Schema}].[{table}]";
        await fixture.Exec(
            $"CREATE TABLE {name} (RowId int IDENTITY(1,1) CONSTRAINT [PK_{table}] PRIMARY KEY CLUSTERED, Id uniqueidentifier NOT NULL, IsCurrent bit NOT NULL, "
            + "IsDeleted bit NOT NULL, ModifyDate datetimeoffset(7) NULL, Name nvarchar(100) NULL); "
            + (plainIndex ? $"CREATE INDEX [IX_{table}_Id] ON {name}(Id); " : string.Empty)
            + $"CREATE INDEX [IX_{table}_IsCurrent] ON {name}(IsCurrent); "
            + $"CREATE UNIQUE INDEX [UX_{table}_Id_Current] ON {name}(Id) WHERE IsCurrent = 1; "
            + $"INSERT INTO {name} (Id, IsCurrent, IsDeleted) VALUES ('{Written}', 0, 0), ('{Written}', 0, 0), ('{Written}', 0, 0), ('{Written}', 0, 0), ('{Written}', 1, 0); "
            + $"UPDATE STATISTICS {name} WITH FULLSCAN; "
            + $"INSERT INTO {name} (Id, IsCurrent, IsDeleted) VALUES ('{Held}', 1, 0);");
        return table;
    }

    private async Task<int> RowsOf(IDataCommand command, string table)
    {
        await using var connection = await fixture.Open();
        return await RowsOf(command, table, connection, null);
    }

    private async Task<int> RowsOf(IDataCommand command, string table, SqlConnection connection, SqlTransaction? transaction)
    {
        var container = Container(fixture, table, Columns);
        container.Setup(c => c.Keys).Returns(TestPrimaryKeys.On("RowId"));
        var translated = await Translate(command, container.Object, TestContext.Current.CancellationToken);
        translated.HasSucceeded(out var statement).ShouldBeTrue(translated.CurrentMessage);
        await using (var limit = new SqlCommand("SET LOCK_TIMEOUT 1000", connection, transaction))
            await limit.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        await using var native = statement!;
        native.Connection = connection;
        native.Transaction = transaction;
        await using var reader = await native.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = 0;
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            rows++;
        await reader.CloseAsync();
        return reader.RecordsAffected > 0 ? reader.RecordsAffected : rows;
    }
}
