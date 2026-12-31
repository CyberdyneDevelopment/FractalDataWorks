using System;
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

/// <summary>
/// A scratch database with the tables the apps package ships, under their row security (FDW-9993), and the domain tables of the things an app holds (FDW-9999).
/// </summary>
public sealed class AppDatabaseFixture : ScratchTablesFixture
{
    internal const string StoreName = "PlatformConfiguration";

    internal const string Schema = "app";

    private static readonly string[] Tables =
        ["app.sql", "app.App.sql", "app.AppConfiguration.sql", "app.AppService.sql", "app.TenantApp.sql", "app.OrganizationAppRemoval.sql", "app.AppResource.sql"];

    private static readonly string[] Security =
    [
        "security.sql", "tenant.sql", "tenant.UserTenantsConfiguration.sql", "security.VisibilityGroup.sql", "tenant.TenantOrgAccess.sql",
        "security.fn_TenantFilter.sql", "security.fn_TenantWriteFilter.sql",
    ];

    private static readonly string[] Things =
    [
        "data.sql", "pipe.sql", "conn.sql", "data.DataSet.sql", "pipe.Pipeline.sql", "conn.Connection.sql", "conn.SqliteConnectionConfiguration.sql",
        "conn.SqliteConnectionProperty.sql",
    ];

    // ConfigurationDb reads row versions (FDW-9487).
    protected override IReadOnlyList<string> DatabaseOptions(string database)
        => [$"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE"];

    protected override IEnumerable<string> ScriptFiles()
        => Tables.Select(script => Path.Combine(AppContext.BaseDirectory, "AppTables", script))
            .Concat(Security.Select(script => Path.Combine(AppContext.BaseDirectory, "DataTestTables", script)))
            .Append(Path.Combine(AppContext.BaseDirectory, "AppTables", "security.AppPolicy.sql"))
            .Concat(Things.Select(script => Path.Combine(AppContext.BaseDirectory, "ScopedTables", script)));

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
                        await Container(Schema, "App", Key("PK_App", "Physical", "RowId"), Key("PK_App_Logical", "Logical", "Id")),
                        await Container(Schema, "AppConfiguration", Key("PK_AppConfiguration", "Physical", "RowId"), Owned("AppConfiguration", "App", "AppRowId")),
                        await Container(Schema, "AppService", Key("PK_AppService", "Physical", "RowId"), Owned("AppService", "AppConfiguration", "AppConfigurationRowId")),
                        await Container(Schema, "TenantApp", Key("PK_TenantApp", "Physical", "RowId"), Key("PK_TenantApp_Logical", "Logical", "Id")),
                        await Container(Schema, "OrganizationAppRemoval", Key("PK_OrganizationAppRemoval", "Physical", "RowId"), Key("PK_OrganizationAppRemoval_Logical", "Logical", "Id")),
                        await Container(Schema, "AppResource", Key("PK_AppResource", "Physical", "RowId"), Key("PK_AppResource_Logical", "Logical", "Id")),
                    ],
                },
                new DataPathConfiguration { Name = "data", PathValue = "data", Containers = [await Thing("data", "DataSet")] },
                new DataPathConfiguration { Name = "pipe", PathValue = "pipe", Containers = [await Thing("pipe", "Pipeline")] },
                new DataPathConfiguration
                {
                    Name = "conn",
                    PathValue = "conn",
                    Containers =
                    [
                        await Thing("conn", "Connection"),
                        await Container("conn", "SqliteConnectionConfiguration", Key("PK_SqliteConnectionConfiguration", "Physical", "RowId"), Owned("SqliteConnectionConfiguration", "Connection", "ConnectionRowId")),
                        await Container("conn", "SqliteConnectionProperty", Key("PK_SqliteConnectionProperty", "Physical", "RowId"), Owned("SqliteConnectionProperty", "SqliteConnectionConfiguration", "SqliteConnectionConfigurationRowId")),
                    ],
                },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private Task<DataContainerConfiguration> Thing(string schema, string table)
        => Container(schema, table, Key($"PK_{table}", "Physical", "RowId"), Key($"PK_{table}_Logical", "Logical", "Id"));
}
