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

/// <summary>The glossary term and data set annotation tables of the quality package, with their row security (FDW-9918).</summary>
public sealed class CatalogDatabaseFixture : ScratchTablesFixture
{
    internal const string StoreName = "PlatformConfiguration";

    internal const string Schema = "catalog";

    // The tenant tables and functions the row security reads are the ones the data test suite fixture also copies.
    private static readonly string[] Tenancy =
    [
        "security.sql", "tenant.sql", "tenant.UserTenantsConfiguration.sql", "security.VisibilityGroup.sql", "tenant.TenantOrgAccess.sql",
        "security.fn_TenantFilter.sql", "security.fn_TenantWriteFilter.sql",
    ];

    private static readonly string[] Catalog =
    [
        "catalog.DataSetAnnotation.sql", "catalog.DataSetAnnotationConfiguration.sql", "catalog.DataSetAnnotationFieldBusinessName.sql",
        "catalog.DataSetAnnotationFieldDescription.sql", "catalog.GlossaryTerm.sql", "catalog.GlossaryTermConfiguration.sql",
        "catalog.GlossaryTermRelation.sql", "catalog.GlossaryTermLinkedDataSet.sql", "catalog.GlossaryTermVersion.sql",
        "catalog.GlossaryTermVersionConfiguration.sql", "security.QualityPolicy.sql",
    ];

    protected override IEnumerable<string> ScriptFiles()
        => new[] { Path.Combine(AppContext.BaseDirectory, "CatalogTables", "catalog.sql") }
            .Concat(Tenancy.Select(script => Path.Combine(AppContext.BaseDirectory, "DataTestTables", script)))
            .Concat(Catalog.Select(script => Path.Combine(AppContext.BaseDirectory, "CatalogTables", script)));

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
                        await Root("GlossaryTerm"),
                        await Child("GlossaryTermConfiguration", "GlossaryTerm", "GlossaryTermRowId"),
                        await Child("GlossaryTermRelation", "GlossaryTermConfiguration", "GlossaryTermConfigurationRowId"),
                        await Child("GlossaryTermLinkedDataSet", "GlossaryTermConfiguration", "GlossaryTermConfigurationRowId"),
                        await Root("DataSetAnnotation"),
                        await Child("DataSetAnnotationConfiguration", "DataSetAnnotation", "DataSetAnnotationRowId"),
                        await Child("DataSetAnnotationFieldBusinessName", "DataSetAnnotationConfiguration", "DataSetAnnotationConfigurationRowId"),
                        await Child("DataSetAnnotationFieldDescription", "DataSetAnnotationConfiguration", "DataSetAnnotationConfigurationRowId"),
                    ],
                },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private Task<DataContainerConfiguration> Root(string table)
        => Container(Schema, table, Key($"PK_{table}", "Physical", "RowId"), Key($"UQ_{table}_Id", "Logical", "Id"));

    private Task<DataContainerConfiguration> Child(string table, string owner, string ownerColumn)
        => Container(Schema, table, Key($"PK_{table}", "Physical", "RowId"), Key($"UQ_{table}_Id", "Logical", "Id"), Owned(table, owner, ownerColumn));
}
