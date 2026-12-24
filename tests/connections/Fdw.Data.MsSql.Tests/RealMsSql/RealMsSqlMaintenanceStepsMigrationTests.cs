using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// The migration FDW-10373.sql of the databases repository on a scratch database. Skipped without <see cref="RealMsSqlFixture.ConnectionVariable"/>; with it, a missing
/// databases repository or file fails the test.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlMaintenanceStepsMigrationTests : IAsyncLifetime
{
    private const string TableFile = "ConfigurationDb/pipe/Tables/pipe.PipelineComponent.sql";
    private const string Migration = "scripts/migrations/FDW-10373.sql";

    private static readonly string[] Added =
    [
        "AllTables", "MaintainedTables", "ReorganizePercent", "RebuildPercent", "MinimumPages", "BackupDestination", "ProcedureName", "DateColumn", "AgeDays", "DateTimeZone", "TimeoutSeconds",
    ];

    private static readonly string[] Dropped = ["CK_PipelineComponent_Container", "CK_PipelineComponent_Physical"];

    private readonly string? _server = Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable);
    private readonly string _database = $"fdw10373_{Guid.NewGuid():N}"[..28];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        if (!string.IsNullOrWhiteSpace(_server))
            await OnServer($"CREATE DATABASE [{_database}] COLLATE Latin1_General_100_CI_AS_SC_UTF8", Ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (!string.IsNullOrWhiteSpace(_server))
        {
            await OnServer(
                $"IF DB_ID(N'{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END",
                CancellationToken.None);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheMigrationMakesTheTableOfTheTableFileAndASecondRunChangesNothing()
    {
        await BuildTheTable();
        var ofTheFile = await Columns();
        ofTheFile.TakeLast(Added.Length).Select(column => column.Split('|')[0]).ShouldBe(Added);
        var checksOfTheFile = await Checks();
        checksOfTheFile.ShouldNotBeEmpty();

        // The table as 1.10 has it, with a component in it.
        await Script($"ALTER TABLE pipe.PipelineComponent DROP COLUMN {string.Join(", ", Added)}");
        await Script(
            """
            ALTER TABLE pipe.PipelineComponent ADD
                CONSTRAINT CK_PipelineComponent_Container CHECK ((ContainerName IS NULL AND PathName IS NULL) OR DataStoreName IS NOT NULL),
                CONSTRAINT CK_PipelineComponent_Physical CHECK ((PhysicalPath IS NULL AND PhysicalName IS NULL) OR ContainerName IS NOT NULL OR DataSetName IS NOT NULL)
            """);
        await Script("INSERT pipe.PipelineComponent (Id, GraphPipelineConfigurationRowId, [Name], ComponentType) VALUES (NEWID(), 1, 'Wait', 'Delay')");
        var row = await Values("SELECT CONCAT(RowId, '|', Id, '|', [Name], '|', ModifyDate) FROM pipe.PipelineComponent");

        (await Script(await RepositoryFile(Migration))).ShouldBe(
            [.. Added.Select(column => $"FDW-10373: pipe.PipelineComponent.{column} added."), .. Dropped.Select(constraint => $"FDW-10373: pipe.{constraint} dropped.")]);
        (await Columns()).ShouldBe(ofTheFile);
        (await Checks()).ShouldBe(checksOfTheFile);

        (await Script(await RepositoryFile(Migration))).ShouldBe(
            [
                .. Added.Select(column => $"FDW-10373: pipe.PipelineComponent.{column}: nothing to do (the column exists, or there is no such table in this database)."),
                .. Dropped.Select(constraint => $"FDW-10373: pipe.{constraint}: nothing to do (there is no such constraint in this database)."),
            ]);
        (await Columns()).ShouldBe(ofTheFile);
        (await Checks()).ShouldBe(checksOfTheFile);
        (await Values("SELECT CONCAT(RowId, '|', Id, '|', [Name], '|', ModifyDate) FROM pipe.PipelineComponent")).ShouldBe(row);
        (await Values($"SELECT 'set' FROM pipe.PipelineComponent WHERE COALESCE({string.Join(", ", Added.Select(column => $"CONVERT(nvarchar(max), {column})"))}) IS NOT NULL")).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheTableTakesAComponentWhoseStoreOrContainerARunParameterSupplies()
    {
        await BuildTheTable();

        // A supplied setting has no value in its own column; the binding is a row of another table.
        await Script(
            """
            INSERT pipe.PipelineComponent (Id, GraphPipelineConfigurationRowId, [Name], ComponentType, PathName, ContainerName) VALUES (NEWID(), 1, 'StoreSupplied', 'PurgeRows', 'dbo', 'Log');
            INSERT pipe.PipelineComponent (Id, GraphPipelineConfigurationRowId, [Name], ComponentType, DataStoreName, PhysicalName) VALUES (NEWID(), 1, 'ContainerSupplied', 'ContainerSource', 'Files', 'today.csv');
            """);

        (await Values("SELECT CONVERT(nvarchar(256), [Name]) FROM pipe.PipelineComponent ORDER BY RowId")).ShouldBe(["StoreSupplied", "ContainerSupplied"]);
    }

    // The table from its own file. Its parent has only the key the file refers to.
    private async Task BuildTheTable()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(_server), $"Set {RealMsSqlFixture.ConnectionVariable} to a SQL Server connection string that may create a database.");
        await Script("CREATE SCHEMA pipe");
        await Script("CREATE TABLE pipe.GraphPipelineConfiguration (RowId INT NOT NULL PRIMARY KEY); INSERT pipe.GraphPipelineConfiguration (RowId) VALUES (1);");
        await Script(await RepositoryFile(TableFile));
    }

    // Each column in the table's order: its type, length, collation, whether it takes NULL and whether it has a default.
    private Task<List<string>> Columns() => Values(
        """
        SELECT CONCAT(c.[name], '|', TYPE_NAME(c.user_type_id), '|', c.max_length, '|', c.collation_name, '|', c.is_nullable, '|', IIF(c.default_object_id = 0, 0, 1))
        FROM sys.columns AS c
        WHERE c.[object_id] = OBJECT_ID(N'pipe.PipelineComponent')
        ORDER BY c.column_id
        """);

    private Task<List<string>> Checks() => Values(
        "SELECT CONCAT([name], '|', [definition]) FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'pipe.PipelineComponent') ORDER BY [name]");

    private static Task<string> RepositoryFile(string file)
    {
        var root = Environment.GetEnvironmentVariable(ClaimDatabaseFixture.DatabasesPathVariable);
        root.ShouldNotBeNullOrWhiteSpace($"{ClaimDatabaseFixture.DatabasesPathVariable} must hold the path of a checkout of the databases repository.");
        return File.ReadAllTextAsync(Path.Combine(root, file), Ct);
    }

    // The batches between GO lines on one connection, as sqlcmd runs them. Returns what the migration printed.
    private async Task<List<string>> Script(string script)
    {
        var printed = new List<string>();
        await using var connection = await Open();
        connection.InfoMessage += (_, message) => printed.AddRange(message.Errors.Cast<SqlError>().Select(line => line.Message));
        foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase).Where(batch => !string.IsNullOrWhiteSpace(batch)))
        {
            await using var run = new SqlCommand(batch, connection);
            await run.ExecuteNonQueryAsync(Ct);
        }

        return [.. printed.Where(line => line.StartsWith("FDW-10373:", StringComparison.Ordinal))];
    }

    private async Task<List<string>> Values(string sql)
    {
        await using var connection = await Open();
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var values = new List<string>();
        while (await reader.ReadAsync(Ct))
            values.Add(reader.GetString(0));
        return values;
    }

    private async Task<SqlConnection> Open()
    {
        var connection = new SqlConnection(new SqlConnectionStringBuilder(_server) { InitialCatalog = _database, Pooling = false }.ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private async Task OnServer(string sql, CancellationToken cancellationToken)
    {
        await using var master = new SqlConnection(_server);
        await master.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, master);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
