using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The tables of roles, glossary terms and users as their packages ship them, the first two marked as holding configuration instances (FDW-10717).</summary>
public sealed class ConfigurationInstanceDatabaseFixture : ScratchTablesFixture
{
    private static readonly string[][] Scripts =
    [
        ["TenantTables", "authz.sql"], ["TenantTables", "authz.Role.sql"],
        ["CatalogTables", "catalog.sql"], ["CatalogTables", "catalog.GlossaryTerm.sql"],
        ["TenantTables", "usr.sql"], ["UsersTables", "usr.Users.sql"],
    ];

    protected override IEnumerable<string> ScriptFiles()
        => Scripts.Select(script => Path.Combine(AppContext.BaseDirectory, script[0], script[1]));

    internal async Task<IDataStore> Store()
    {
        var builder = new UsersTableStoreBuilder();
        var configured = builder.Configure(new DataStoreImplementationConfiguration
        {
            ConnectionId = Guid.NewGuid(),
            Id = Guid.CreateVersion7(),
            Name = UsersDatabaseFixture.StoreName,
            Paths =
            [
                new DataPathConfiguration { Name = "authz", PathValue = "authz", Containers = [await Table("authz", "Role", marked: true)] },
                new DataPathConfiguration { Name = "catalog", PathValue = "catalog", Containers = [await Table("catalog", "GlossaryTerm", marked: true)] },
                new DataPathConfiguration { Name = "usr", PathValue = "usr", Containers = [await Table("usr", "Users", marked: null)] },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private async Task<DataContainerConfiguration> Table(string schema, string table, bool? marked)
    {
        var container = await Container(schema, table, Key($"PK_{table}", "Physical", "RowId"), Key($"UQ_{table}_Id", "Logical", "Id"));
        container.HoldsConfigurationInstances = marked;
        return container;
    }
}
