using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Microsoft.Data.SqlClient;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// A scratch database with the tenant tables under their row security, the organization tables, and the three tables that hold a tenant's row id (FDW-9987).
/// </summary>
public sealed class TenantDatabaseFixture : ScratchTablesFixture
{
    internal const string StoreName = "PlatformConfiguration";

    internal const string Schema = "tenant";

    internal const string PersonUser = "tenant_person";

    private static readonly string[] Security =
    [
        "security.sql", "tenant.sql", "tenant.UserTenantsConfiguration.sql", "security.VisibilityGroup.sql", "tenant.TenantOrgAccess.sql",
        "security.fn_TenantFilter.sql", "security.fn_TenantWriteFilter.sql",
    ];

    private static readonly string[] Tenants =
    [
        "security.fn_SharedWriteFilter.sql", "tenant.Tenants.sql", "tenant.GlobalTenantConfiguration.sql", "tenant.NormalTenantConfiguration.sql",
        "tenant.SystemTenantConfiguration.sql", "security.MultitenancyDatabasePolicy.sql",
    ];

    private static readonly string[] Organizations = ["tenant.Organization.sql", "tenant.OrganizationConfiguration.sql"];

    private static readonly string[] Belongings =
    [
        "authz.sql", "sched.sql", "settings.sql", "authz.Role.sql", "authz.RoleConfiguration.sql", "sched.Schedule.sql", "settings.RoleSetting.sql",
        "settings.RoleSettingConfiguration.sql",
    ];

    // ConfigurationDb reads row versions (FDW-9487).
    protected override IReadOnlyList<string> DatabaseOptions(string database)
        => [$"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE"];

    protected override IEnumerable<string> ScriptFiles()
        => Security.Select(script => Path.Combine(AppContext.BaseDirectory, "DataTestTables", script))
            .Concat(Tenants.Select(script => Path.Combine(AppContext.BaseDirectory, "TenantTables", script)))
            .Concat(Organizations.Select(script => Path.Combine(AppContext.BaseDirectory, "RealMsSql", "Tables", script)))
            .Concat(Belongings.Select(script => Path.Combine(AppContext.BaseDirectory, "TenantTables", script)));

    /// <summary>Opens a connection that is a person's: a database user the row security applies to, signed in and acting in a tenant.</summary>
    internal async Task<SqlConnection> OpenAs(Guid person, Guid tenant)
    {
        var connection = await Open();

        // Sent without parameters: a statement with parameters runs in a scope of its own, and EXECUTE AS ends with it.
        await using var command = new SqlCommand(
            string.Create(
                CultureInfo.InvariantCulture,
                $"EXEC sys.sp_set_session_context N'UserId', '{person:D}'; EXEC sys.sp_set_session_context N'TenantId', '{tenant:D}'; EXECUTE AS USER = N'{PersonUser}';"),
            connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    /// <summary>Makes a person who is a member of a tenant, and the database user a person's connection runs as.</summary>
    internal async Task<Guid> Person(Guid tenant)
    {
        var person = Guid.CreateVersion7();
        await Rows(
            $"IF USER_ID(N'{PersonUser}') IS NULL BEGIN CREATE USER {PersonUser} WITHOUT LOGIN; "
            + $"GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::tenant TO {PersonUser}; END; "
            + "INSERT tenant.UserTenantsConfiguration (UserId, TenantId, UserTenantsId) VALUES (@person, @tenant, NEWID());",
            ("@person", person), ("@tenant", tenant));
        return person;
    }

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
                    Containers =
                    [
                        await Container(Schema, "Tenants", Key("PK_Tenants", "Physical", "RowId"), Key("PK_Tenants_Logical", "Logical", "Id")),
                        await Implementation("GlobalTenantConfiguration", "Tenants", "TenantsRowId"),
                        await Implementation("NormalTenantConfiguration", "Tenants", "TenantsRowId"),
                        await Implementation("SystemTenantConfiguration", "Tenants", "TenantsRowId"),
                        await Container(Schema, "Organization", Key("PK_Organization", "Physical", "RowId"), Key("PK_Organization_Logical", "Logical", "Id")),
                        await Implementation("OrganizationConfiguration", "Organization", "OrganizationRowId"),
                    ],
                },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.Value.ShouldNotBeNull();
    }

    private Task<DataContainerConfiguration> Implementation(string table, string owner, string field)
        => Container(Schema, table, Key($"PK_{table}", "Physical", "RowId"), Owned(table, owner, field));
}
