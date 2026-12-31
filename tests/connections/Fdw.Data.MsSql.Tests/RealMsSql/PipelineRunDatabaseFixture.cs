using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A scratch database with the operational tables of a pipeline run (FDW-10331).</summary>
public sealed class PipelineRunDatabaseFixture : ScratchTablesFixture
{
    internal const string StoreName = "Ops";

    private static readonly string[] Files =
    [
        "OpsDb/etl/etl.sql", "OpsDb/etl/Tables/etl.PipelineTriggerKey.sql", "OpsDb/etl/Tables/etl.PipelineExecution.sql", "OpsDb/etl/Tables/etl.PipelineRunRequest.sql",
        "OpsDb/etl/Tables/etl.PipelineWatermark.sql",
        "OpsDb/ops/ops.sql", "OpsDb/ops/Tables/ops.ExecutionItem.sql", "OpsDb/ops/Tables/ops.ExecutionEvent.sql",
        "ConfigurationDb/sched/sched.sql", "ConfigurationDb/sched/Tables/sched.ScheduleHistory.sql",
    ];

    /// <inheritdoc />
    protected override IReadOnlyList<string> DatabaseOptions(string database)
        => [$"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE"];

    /// <inheritdoc />
    protected override IEnumerable<string> ScriptFiles()
    {
        var root = Environment.GetEnvironmentVariable(ClaimDatabaseFixture.DatabasesPathVariable);
        if (string.IsNullOrWhiteSpace(root))
            throw new InvalidOperationException($"{RealMsSqlFixture.ConnectionVariable} is set, so {ClaimDatabaseFixture.DatabasesPathVariable} must hold the path of a checkout of the databases repository.");

        return Files.Select(file => Path.Combine(root, file));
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
                    Name = "etl",
                    PathValue = "etl",
                    Containers =
                    [
                        await Table("etl", "PipelineTriggerKey"), await Table("etl", "PipelineExecution"), await Table("etl", "PipelineRunRequest"), await Table("etl", "PipelineWatermark"),
                    ],
                },
                new DataPathConfiguration { Name = "ops", PathValue = "ops", Containers = [await Table("ops", "ExecutionItem"), await Table("ops", "ExecutionEvent")] },
            ],
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        return store.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private Task<DataContainerConfiguration> Table(string schema, string table)
        => Container(schema, table, Key($"PK_{schema}_{table}", "Physical", "RowId"), Key($"UQ_{schema}_{table}_Id", "Logical", "Id"));
}
