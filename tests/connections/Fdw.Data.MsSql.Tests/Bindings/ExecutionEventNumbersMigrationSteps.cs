using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Microsoft.Data.SqlClient;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>
/// The steps of ExecutionEventNumbersMigration.feature (FDW-9639): a throwaway database of the scenario's own on the SQL Server
/// <see cref="RealMsSqlFixture.ConnectionVariable"/> names, built from the databases repository <see cref="ClaimDatabaseFixture.DatabasesPathVariable"/>
/// names, and the repository's FDW-9639.sql run on it batch by batch on one connection, as sqlcmd runs it, with what it prints kept. Without a server the
/// scenario is skipped and says so; with one, a missing repository or file fails it, naming what is missing.
/// </summary>
[Binding]
internal sealed class ExecutionEventNumbersMigrationSteps(IUnitTestRuntimeProvider runtime)
{
    private const string Migration = "scripts/migrations/FDW-9639.sql";

    private static readonly string[] OpsFiles = ["OpsDb/ops/Tables/ops.ExecutionItem.sql", "OpsDb/ops/Tables/ops.ExecutionEvent.sql"];

    private readonly string? _server = Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable);
    private readonly string _database = $"fdw9639_{Guid.NewGuid():N}"[..24];
    private readonly Dictionary<string, Guid> _items = new(StringComparer.Ordinal);
    private readonly List<string> _printed = [];
    private SqlException? _stopped;
    private bool _created;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Given("an OpsDb whose event index is not unique")]
    public async Task AnOpsDbWhoseIndexIsNotUnique()
    {
        await CreateDatabase();
        await Run("CREATE SCHEMA ops");
        foreach (var file in OpsFiles)
            await RunScript(await File.ReadAllTextAsync(RepositoryFile(file), Ct));

        // Why: the index as 1.9 declared it, so an item can repeat a number as it could before FDW-9639.
        await Run("DROP INDEX IX_ops_ExecutionEvent_ExecutionItemId ON ops.ExecutionEvent; CREATE INDEX IX_ops_ExecutionEvent_ExecutionItemId ON ops.ExecutionEvent(ExecutionItemId, SequenceNumber);");
    }

    [Given("a database with no ops.ExecutionEvent")]
    public Task ADatabaseWithNoEvents() => CreateDatabase();

    [Given("the item {string} holds events numbered {string}")]
    public async Task TheItemHoldsEvents(string name, string numbers)
    {
        var id = Guid.NewGuid();
        _items[name] = id;
        await Run(
            "INSERT ops.ExecutionItem (Id, RootExecutionItemId, ItemType, [Name], TenantId) VALUES (@Id, @Id, 'Job', @Name, @Tenant)",
            ("@Id", id), ("@Name", name), ("@Tenant", Guid.NewGuid()));
        foreach (var number in Numbers(numbers))
            await Run("INSERT ops.ExecutionEvent (Id, ExecutionItemId, SequenceNumber, EventType) VALUES (NEWID(), @Id, @Number, 'Step')", ("@Id", id), ("@Number", number));
    }

    [When("the FDW-9639 migration runs")]
    public async Task TheMigrationRuns()
    {
        _printed.Clear();
        _stopped = null;
        try
        {
            await RunScript(await File.ReadAllTextAsync(RepositoryFile(Migration), Ct));
        }
        catch (SqlException stopped)
        {
            _stopped = stopped;
        }
    }

    [Then("it printed {string}")]
    public void ItPrinted(string text)
    {
        Assert.Null(_stopped);
        Assert.Equal(text, Assert.Single(_printed));
    }

    [Then("the item {string} holds events numbered {string}, in the order they were written")]
    public async Task TheItemHoldsEventsInOrder(string name, string numbers)
        => Assert.Equal(Numbers(numbers), await Values<int>("SELECT SequenceNumber FROM ops.ExecutionEvent WHERE ExecutionItemId = @Id ORDER BY RowId", ("@Id", _items[name])));

    [Then("the event index is unique")]
    public async Task TheEventIndexIsUnique()
        => Assert.Equal(
            new[] { true },
            await Values<bool>("SELECT is_unique FROM sys.indexes WHERE [name] = N'IX_ops_ExecutionEvent_ExecutionItemId' AND [object_id] = OBJECT_ID(N'ops.ExecutionEvent')"));

    [Then("an event that repeats number {int} of the item {string} is refused")]
    public async Task ARepeatedNumberIsRefused(int number, string name)
    {
        var refused = await Assert.ThrowsAsync<SqlException>(
            () => Run("INSERT ops.ExecutionEvent (Id, ExecutionItemId, SequenceNumber, EventType) VALUES (NEWID(), @Id, @Number, 'Step')", ("@Id", _items[name]), ("@Number", number)));

        // 2601: a duplicate key row in a unique index.
        Assert.Equal(2601, refused.Number);
    }

    [Then("it stopped with the error {int}")]
    public async Task ItStoppedWith(int number)
    {
        Assert.Equal(number, Assert.IsType<SqlException>(_stopped).Number);
        Assert.Equal(new[] { 0 }, await Values<int>("SELECT COUNT(*) FROM sys.tables"));
    }

    [AfterScenario]
    public async Task DropTheDatabase()
    {
        if (!_created)
            return;

        await using var master = new SqlConnection(_server);
        await master.OpenAsync(CancellationToken.None);
        await using var drop = new SqlCommand(
            $"IF DB_ID(N'{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END", master);
        await drop.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private static int[] Numbers(string numbers)
        => [.. numbers.Split(',', StringSplitOptions.TrimEntries).Select(number => int.Parse(number, CultureInfo.InvariantCulture))];

    private static string RepositoryFile(string file)
    {
        var root = Environment.GetEnvironmentVariable(ClaimDatabaseFixture.DatabasesPathVariable);
        if (string.IsNullOrWhiteSpace(root))
            throw new InvalidOperationException($"{RealMsSqlFixture.ConnectionVariable} is set, so the FDW-9639 migration scenarios run, and they need {ClaimDatabaseFixture.DatabasesPathVariable} to name a checkout of the databases repository. It is not set.");

        var path = Path.Combine(root, file);
        return File.Exists(path) ? path : throw new InvalidOperationException($"{ClaimDatabaseFixture.DatabasesPathVariable} is '{root}', and it does not hold {file}.");
    }

    private async Task CreateDatabase()
    {
        if (string.IsNullOrWhiteSpace(_server))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to a SQL Server connection string that may create a database to run the FDW-9639 migration scenarios.");

        await using var master = new SqlConnection(_server);
        await master.OpenAsync(Ct);
        await using var create = new SqlCommand($"CREATE DATABASE [{_database}]", master);
        await create.ExecuteNonQueryAsync(Ct);
        _created = true;
    }

    private async Task<SqlConnection> Open()
    {
        var connection = new SqlConnection(new SqlConnectionStringBuilder(_server) { InitialCatalog = _database, Pooling = false }.ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private async Task Run(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Open();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(Ct);
    }

    // Each batch between GO lines on one connection, so what a batch sets (the session context) holds for the next, as under sqlcmd; PRINT is kept.
    private async Task RunScript(string script)
    {
        await using var connection = await Open();
        connection.InfoMessage += (_, message) => _printed.Add(message.Message);
        foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase).Where(b => !string.IsNullOrWhiteSpace(b)))
        {
            await using var run = new SqlCommand(batch, connection);
            await run.ExecuteNonQueryAsync(Ct);
        }
    }

    private async Task<List<T>> Values<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Open();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var values = new List<T>();
        while (await reader.ReadAsync(Ct))
            values.Add(reader.GetFieldValue<T>(0));
        return values;
    }
}
