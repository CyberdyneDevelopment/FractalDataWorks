using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A scratch database with the tables of a Sqlite connection and of the connection grants, as their package ships them (FDW-11041).</summary>
public sealed class ConnectionGrantDatabaseFixture : ScratchTablesFixture
{
    // Each table after the tables it refers to.
    private static readonly string[] Tables =
    [
        "conn.Connection", "conn.SqliteConnectionConfiguration", "conn.SqliteConnectionProperty",
        "tenant.ConnectionGrant", "tenant.ConnectionGrantConfiguration",
    ];

    protected override IEnumerable<string> ScriptFiles()
        => new[] { "ScopedTables/conn.sql", "DataTestTables/tenant.sql" }
            .Concat(Tables.Select(table => $"ScopedTables/{table}.sql"))
            .Select(script => Path.Combine(System.AppContext.BaseDirectory, script));

    internal async Task<IDataStore> Store()
    {
        var references = await Rows(
            "SELECT OBJECT_SCHEMA_NAME(c.parent_object_id) AS TableSchema, OBJECT_NAME(c.parent_object_id) AS TableName, OBJECT_NAME(c.referenced_object_id) AS OwnerName, "
            + "COL_NAME(c.parent_object_id, c.parent_column_id) AS FieldName FROM sys.foreign_key_columns c");
        var paths = new List<DataPathConfiguration>();
        foreach (var tables in Tables.Select(table => table.Split('.')).GroupBy(table => table[0], System.StringComparer.Ordinal))
        {
            var containers = new List<DataContainerConfiguration>();
            foreach (var table in tables.Select(name => name[1]))
            {
                var owners = references
                    .Where(row => string.Equals((string?)row["TableSchema"], tables.Key, System.StringComparison.Ordinal) && string.Equals((string?)row["TableName"], table, System.StringComparison.Ordinal))
                    .Select(row => Owned(table, (string)row["OwnerName"]!, (string)row["FieldName"]!));
                containers.Add(await Container(tables.Key, table, [Key($"PK_{table}", "Physical", "RowId"), Key($"PK_{table}_Logical", "Logical", "Id"), .. owners]));
            }

            paths.Add(new DataPathConfiguration { Name = tables.Key, PathValue = tables.Key, Containers = containers });
        }

        var builder = new UsersTableStoreBuilder();
        var configured = builder.Configure(new DataStoreImplementationConfiguration
        {
            ConnectionId = System.Guid.NewGuid(),
            Id = System.Guid.CreateVersion7(),
            Name = ScopedDomainsFixture.StoreName,
            Paths = paths,
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.ShouldHaveSucceeded().ShouldNotBeNull();
    }
}
