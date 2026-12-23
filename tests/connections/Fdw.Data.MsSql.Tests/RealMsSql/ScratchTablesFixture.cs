using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Microsoft.Data.SqlClient;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A scratch database holding the tables a fixture names, and the data store that describes them.</summary>
public abstract class ScratchTablesFixture : IAsyncLifetime
{
    private readonly string? _connectionString = Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable);

    public string Database { get; } = $"fdwtables_{Guid.NewGuid():N}"[..28];

    public void RequireDatabase()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            Assert.Skip($"Set {RealMsSqlFixture.ConnectionVariable} to a SQL Server connection string that may create a database to run the tests that write to scratch tables.");
    }

    public async Task<SqlConnection> Open()
    {
        RequireDatabase();
        var connection = new SqlConnection(new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = Database, Pooling = false }.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    /// <summary>Opens a connection whose session is a tenant's, so the rows written on it are that tenant's.</summary>
    public async Task<SqlConnection> OpenIn(Guid tenant)
    {
        var connection = await Open();
        await using var command = new SqlCommand("EXEC sys.sp_set_session_context N'TenantId', @tenant;", connection);
        command.Parameters.AddWithValue("@tenant", tenant);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    public async Task<List<Dictionary<string, object?>>> Rows(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Open();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        return await SqlServerRows.Read(reader, TestContext.Current.CancellationToken);
    }

    /// <summary>The options the scratch database is set to once it is created, run in order on the server; none unless a fixture states them.</summary>
    protected virtual IReadOnlyList<string> DatabaseOptions(string database) => [];

    /// <summary>The DDL files, run in order, each split on its GO lines.</summary>
    protected abstract IEnumerable<string> ScriptFiles();

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            return;

        await OnServer([$"CREATE DATABASE [{Database}] COLLATE Latin1_General_100_CI_AS_SC_UTF8", .. DatabaseOptions(Database)]);

        await using var connection = await Open();
        foreach (var file in ScriptFiles())
        {
            var script = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
            foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                .Where(batch => !string.IsNullOrWhiteSpace(batch)))
            {
                await using var command = new SqlCommand(batch, connection);
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            return;

        await OnServer($"ALTER DATABASE [{Database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE", $"DROP DATABASE [{Database}]");
    }

    // A key's id is the same every time for one name, so a foreign key can cite the key of the table it hangs from by id (FDW-9984).
    protected static Guid KeyId(string keyName) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(keyName)));

    protected static DataContainerKeyConfiguration Key(string name, string type, string field)
        => new() { Id = KeyId(name), Name = name, TypeId = type, KeyFields = [new DataContainerKeyFieldConfiguration { Name = field, Ordinal = 0 }] };

    protected static DataContainerKeyConfiguration Owned(string table, string owner, string field)
    {
        var key = Key($"FK_{table}_{owner}", "Foreign", field);
        key.ReferencedKeyId = KeyId($"PK_{owner}");
        return key;
    }

    private async Task OnServer(params string[] statements)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        foreach (var statement in statements)
        {
            await using var command = new SqlCommand(statement, connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    // The columns as the database has them, so they cannot drift from the scripts.
    protected async Task<DataContainerConfiguration> Container(string schema, string table, params DataContainerKeyConfiguration[] keys)
    {
        var columns = await Rows(
            "SELECT c.name AS Name, t.name AS TypeName, c.column_id AS Ordinal, c.is_nullable AS IsNullable, c.is_identity AS IsIdentity, "
            + "CAST(CASE WHEN c.default_object_id = 0 THEN 0 ELSE 1 END AS bit) AS HasDefault "
            + "FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID(@table) ORDER BY c.column_id",
            ("@table", $"{schema}.{table}"));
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
