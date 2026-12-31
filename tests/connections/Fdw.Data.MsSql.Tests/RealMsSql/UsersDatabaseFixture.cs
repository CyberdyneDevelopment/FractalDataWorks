using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Microsoft.Data.SqlClient;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// Gives the overlapping user change tests (FDW-8366) a database of their own with the tables the users domain ships, created before the
/// tests and dropped after them.
/// </summary>
/// <remarks>
/// The connection string comes from <c>FDW_TEST_MSSQL_CONNECTION</c>, a login that may create a database and read its locks (VIEW SERVER
/// STATE), such as the build owner's scratch container. When it is not set the tests report a visible skip. Reads lock and there are no
/// row versions, as on the dev databases, so that a change can meet another's locks.
/// </remarks>
public class UsersDatabaseFixture : IAsyncLifetime
{
    /// <summary>The store the users provider reads and writes.</summary>
    internal const string StoreName = "PlatformConfiguration";

    /// <summary>The schema of the users tables.</summary>
    internal const string Schema = "usr";

    private static readonly string[] Tables = ["Users", "UsersConfiguration"];

    private readonly string? _connectionString = Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable);

    /// <summary>Gets the throwaway database's name.</summary>
    public string Database { get; } = $"fdwusers_{Guid.NewGuid():N}"[..28];

    /// <summary>Skips the calling test visibly when no SQL Server was configured.</summary>
    public void RequireDatabase()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            Assert.Skip($"Set {RealMsSqlFixture.ConnectionVariable} to a SQL Server connection string that may create a database to run the overlapping user change tests.");
    }

    /// <summary>Opens a connection of its own to the throwaway database.</summary>
    /// <returns>The open connection.</returns>
    public async Task<SqlConnection> Open()
    {
        RequireDatabase();
        var connection = new SqlConnection(new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = Database, Pooling = false }.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    /// <summary>Runs a query and returns its rows, keyed by column.</summary>
    /// <param name="sql">The query.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <returns>The rows.</returns>
    public async Task<List<Dictionary<string, object?>>> Rows(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Open();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        return await SqlServerRows.Read(reader, TestContext.Current.CancellationToken);
    }

    /// <summary>Builds the store whose containers are the two tables as this database has them, with the keys the reference host declares.</summary>
    /// <returns>The store.</returns>
    internal async Task<IDataStore> Store()
    {
        var builder = new UsersTableStoreBuilder();
        var configured = builder.Configure(new DataStoreImplementationConfiguration
        {
            ConnectionId = Guid.NewGuid(),
            Id = Guid.CreateVersion7(),
            Name = StoreName,
            Paths =
            [
                new DataPathConfiguration
                {
                    Name = Schema,
                    PathValue = Schema,
                    Containers =
                    [
                        await Container("Users", Key("PK_Users", "Physical", "RowId"), Key("PK_Users_Logical", "Logical", "Id")),
                        await Container("UsersConfiguration", Key("PK_UsersConfiguration", "Physical", "RowId"), OwnerKey()),
                    ],
                },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.HasSucceeded(out var storeValue).ShouldBeTrue(store.CurrentMessage);
        return storeValue.ShouldNotBeNull();
    }

    /// <summary>The options the throwaway database is set to once it is created: here reads lock and there are no row versions (FDW-8366).</summary>
    /// <param name="database">The database's name.</param>
    /// <returns>The statements, run in order on the server.</returns>
    protected virtual IReadOnlyList<string> DatabaseOptions(string database)
        => [$"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT OFF", $"ALTER DATABASE [{database}] SET ALLOW_SNAPSHOT_ISOLATION OFF"];

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            return;

        await OnServer([$"CREATE DATABASE [{Database}] COLLATE Latin1_General_100_CI_AS_SC_UTF8", .. DatabaseOptions(Database)]);

        await using var connection = await Open();
        await Run(connection, $"CREATE SCHEMA {Schema}");
        foreach (var table in Tables)
        {
            var script = await File.ReadAllTextAsync(
                Path.Combine(AppContext.BaseDirectory, "UsersTables", $"{Schema}.{table}.sql"), TestContext.Current.CancellationToken);
            foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                .Where(batch => !string.IsNullOrWhiteSpace(batch)))
                await Run(connection, batch);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            return;

        await OnServer($"ALTER DATABASE [{Database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE", $"DROP DATABASE [{Database}]");
    }

    // A key's id is the same every time for one name, so a foreign key can cite the key of the table it hangs from by id (FDW-9984).
    private static Guid KeyId(string keyName) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(keyName)));

    private static DataContainerKeyConfiguration Key(string name, string type, string field)
        => new() { Id = KeyId(name), Name = name, TypeId = type, KeyFields = [new DataContainerKeyFieldConfiguration { Name = field, Ordinal = 0 }] };

    private static DataContainerKeyConfiguration OwnerKey()
    {
        var key = Key("FK_UsersConfiguration_Users", "Foreign", "UsersRowId");
        key.ReferencedKeyId = KeyId("PK_Users");
        return key;
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task OnServer(params string[] statements)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        foreach (var statement in statements)
            await Run(connection, statement);
    }

    // The columns as the database has them, so they cannot drift from the scripts. The identity and the audit columns are the database's to
    // fill, as the reference host declares them.
    private async Task<DataContainerConfiguration> Container(string table, params DataContainerKeyConfiguration[] keys)
    {
        var columns = await Rows(
            "SELECT c.name AS Name, t.name AS TypeName, c.column_id AS Ordinal, c.is_nullable AS IsNullable, c.is_identity AS IsIdentity, "
            + "CAST(CASE WHEN c.default_object_id = 0 THEN 0 ELSE 1 END AS bit) AS HasDefault "
            + "FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID(@table) ORDER BY c.column_id",
            ("@table", $"{Schema}.{table}"));
        columns.ShouldNotBeEmpty();

        return new DataContainerConfiguration
        {
            Name = table,
            TypeId = "Table",
            Keys = [.. keys],
            Fields = columns.ConvertAll(column => new DataContainerFieldConfiguration
            {
                Name = (string)column["Name"]!,
                DataType = (string)column["TypeName"]!,
                Ordinal = (int)column["Ordinal"]!,
                IsNullable = (bool)column["IsNullable"]!,
                HasDefault = (bool)column["HasDefault"]!,
                IsSystemProvided = (bool)column["IsIdentity"]!
                    || (string)column["Name"]! is "CreateDate" or "CreateBy" or "CreateOnBehalfOf" or "ModifyDate" or "ModifyBy" or "ModifyOnBehalfOf",
            }),
        };
    }
}
