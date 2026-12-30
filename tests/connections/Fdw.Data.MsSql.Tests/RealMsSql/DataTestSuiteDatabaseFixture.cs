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

public sealed class DataTestSuiteDatabaseFixture : ScratchTablesFixture
{
    internal const string StoreName = "PlatformConfiguration";

    internal const string Schema = "testing";

    private static readonly string[] Scripts =
    [
        "testing.sql", "testing.DataTestSuite.sql", "testing.DataTestSuiteConfiguration.sql", "testing.DataTestSuiteTag.sql", "testing.DataTestCase.sql",
        "security.sql", "tenant.sql", "tenant.UserTenantsConfiguration.sql", "security.VisibilityGroup.sql", "tenant.TenantOrgAccess.sql",
        "security.fn_TenantFilter.sql", "security.fn_TenantWriteFilter.sql", "security.TestingPolicy.sql",
    ];

    // ConfigurationDb and OpsDb, whose tables this database holds, both read row versions (FDW-9487, FDW-9949).
    protected override IReadOnlyList<string> DatabaseOptions(string database)
        => [$"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE"];

    protected override IEnumerable<string> ScriptFiles()
        => Scripts.Select(script => Path.Combine(AppContext.BaseDirectory, "DataTestTables", script)).Concat(RunRecordScripts());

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
                        await Container(Schema, "DataTestSuite", Key("PK_DataTestSuite", "Physical", "RowId"), Key("PK_DataTestSuite_Logical", "Logical", "Id")),
                        await Container(Schema, "DataTestSuiteConfiguration", Key("PK_DataTestSuiteConfiguration", "Physical", "RowId"),
                            Owned("DataTestSuiteConfiguration", "DataTestSuite", "DataTestSuiteRowId")),
                        await Container(Schema, "DataTestSuiteTag", Key("PK_DataTestSuiteTag", "Physical", "RowId"),
                            Owned("DataTestSuiteTag", "DataTestSuiteConfiguration", "DataTestSuiteConfigurationRowId")),
                        await Container(Schema, "DataTestCase", Key("PK_DataTestCase", "Physical", "RowId"),
                            Owned("DataTestCase", "DataTestSuiteConfiguration", "DataTestSuiteConfigurationRowId")),
                    ],
                },
                new DataPathConfiguration
                {
                    Name = "ops",
                    PathValue = "ops",
                    Containers =
                    [
                        await Container("ops", "ExecutionItem", Key("PK_ops_ExecutionItem", "Physical", "RowId"), Key("UQ_ops_ExecutionItem_Id", "Logical", "Id")),
                        await Container("ops", "ExecutionEvent", Key("PK_ops_ExecutionEvent", "Physical", "RowId"), Key("UQ_ops_ExecutionEvent_Id", "Logical", "Id")),
                    ],
                },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    // The run record has no copy in the framework: its tables are read from the databases repository the run names.
    private static IEnumerable<string> RunRecordScripts()
    {
        var root = Environment.GetEnvironmentVariable(ClaimDatabaseFixture.DatabasesPathVariable);
        if (string.IsNullOrWhiteSpace(root))
            throw new InvalidOperationException($"{RealMsSqlFixture.ConnectionVariable} is set, so the data test tests run, and they need {ClaimDatabaseFixture.DatabasesPathVariable} to name a checkout of the databases repository. It is not set.");

        return new[] { "OpsDb/ops/ops.sql", "OpsDb/ops/Tables/ops.ExecutionItem.sql", "OpsDb/ops/Tables/ops.ExecutionEvent.sql" }
            .Select(file => Path.Combine(root, file));
    }
}
