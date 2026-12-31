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
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;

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

    // Every table the authorization package's row security covers, because one policy holds them all.
    private static readonly string[] Roles =
    [
        "authz.Permission.sql", "authz.PermissionConfiguration.sql", "authz.RoleMapping.sql", "authz.RolePermission.sql", "authz.RolePermissionConfiguration.sql",
        "authz.UserRole.sql", "authz.UserRoleConfiguration.sql", "usr.UserRoles.sql", "tenant.OrganizationRole.sql", "tenant.OrganizationRoleConfiguration.sql",
        "tenant.OrganizationRolePermission.sql", "security.AuthzPolicy.sql",
    ];

    // ConfigurationDb reads row versions (FDW-9487).
    protected override IReadOnlyList<string> DatabaseOptions(string database)
        => [$"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE"];

    protected override IEnumerable<string> ScriptFiles()
        => Security.Select(script => Path.Combine(AppContext.BaseDirectory, "DataTestTables", script))
            .Concat(Tenants.Select(script => Path.Combine(AppContext.BaseDirectory, "TenantTables", script)))
            .Concat(Organizations.Select(script => Path.Combine(AppContext.BaseDirectory, "RealMsSql", "Tables", script)))
            .Concat(Belongings.Select(script => Path.Combine(AppContext.BaseDirectory, "TenantTables", script)))
            .Append(Path.Combine(AppContext.BaseDirectory, "TenantTables", "usr.sql"))
            .Concat(Roles.Select(script => Path.Combine(AppContext.BaseDirectory, "AuthorizationTables", script)))
            .Concat(new[] { "catalog.sql", "catalog.Description.sql" }.Select(script => Path.Combine(AppContext.BaseDirectory, "ScopedTables", script)));

    /// <summary>Opens a connection that is a person's: a database user the row security applies to, signed in and acting in a tenant.</summary>
    internal Task<SqlConnection> OpenAs(Guid person, Guid tenant) => OpenAs(person, tenant, string.Empty);

    /// <summary>Opens a connection that is a tenant run's: the same database user, acting in a tenant as no person.</summary>
    internal Task<SqlConnection> OpenRun(Guid principal, Guid tenant) => OpenAs(principal, tenant, "EXEC sys.sp_set_session_context N'TenantRun', N'1'; ");

    private async Task<SqlConnection> OpenAs(Guid person, Guid tenant, string further)
    {
        var connection = await Open();

        // Sent without parameters: a statement with parameters runs in a scope of its own, and EXECUTE AS ends with it.
        await using var command = new SqlCommand(
            string.Create(
                CultureInfo.InvariantCulture,
                $"EXEC sys.sp_set_session_context N'UserId', '{person:D}'; EXEC sys.sp_set_session_context N'TenantId', '{tenant:D}'; {further}EXECUTE AS USER = N'{PersonUser}';"),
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
            + $"GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::tenant TO {PersonUser}; GRANT SELECT ON SCHEMA::catalog TO {PersonUser}; END; "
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
                    PathValue = Schema,
                    Containers =
                    [
                        await Container(Schema, "Tenants", Key("PK_Tenants", "Physical", "RowId"), Key("PK_Tenants_Logical", "Logical", "Id")),
                        await Implementation("GlobalTenantConfiguration", "Tenants", "TenantsRowId"),
                        await Implementation("NormalTenantConfiguration", "Tenants", "TenantsRowId"),
                        await Implementation("SystemTenantConfiguration", "Tenants", "TenantsRowId"),
                        await Container(Schema, "Organization", Key("PK_Organization", "Physical", "RowId"), Key("PK_Organization_Logical", "Logical", "Id")),
                        await Implementation("OrganizationConfiguration", "Organization", "OrganizationRowId"),
                        await Container(Schema, "OrganizationRole", Key("PK_OrganizationRole", "Physical", "RowId"), Key("PK_OrganizationRole_Logical", "Logical", "Id")),
                        await Belonging("OrganizationRoleConfiguration", "OrganizationRole", "OrganizationRoleId"),
                        await Belonging("OrganizationRolePermission", "OrganizationRoleConfiguration", "OrganizationRoleConfigurationId"),
                    ],
                },
                new DataPathConfiguration
                {
                    Name = "catalog",
                    PathValue = "catalog",
                    Containers = [await Container("catalog", "Description", Key("PK_Description", "Physical", "RowId"), Key("PK_Description_Logical", "Logical", "Id"))],
                },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private Task<DataContainerConfiguration> Implementation(string table, string owner, string field)
        => Container(Schema, table, Key($"PK_{table}", "Physical", "RowId"), Owned(table, owner, field));

    // A table that holds the durable id of its owner, which no foreign key of the database shows (FdwOwner).
    private Task<DataContainerConfiguration> Belonging(string table, string owner, string field)
    {
        var owned = Owned(table, $"{owner}_Logical", field);
        owned.IsOwner = true;
        return Container(Schema, table, Key($"PK_{table}", "Physical", "RowId"), Key($"PK_{table}_Logical", "Logical", "Id"), owned);
    }
}
