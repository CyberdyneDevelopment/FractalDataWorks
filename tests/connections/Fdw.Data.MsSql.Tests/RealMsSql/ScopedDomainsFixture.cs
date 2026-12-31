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
/// A scratch database with the tables a Simple data set, a Graph pipeline and a Sqlite connection are written to, and those of their links to apps and workspaces, as their packages ship them (FDW-10410).
/// It has no row security, so what a scope holds back is held back by the scope.
/// </summary>
public sealed class ScopedDomainsFixture : ScratchTablesFixture
{
    internal const string StoreName = "PlatformConfiguration";

    private static readonly string[] Schemas = ["conn", "data", "pipe", "transform", "catalog", "app", "workspace", "workflow"];

    // Each table after the tables it refers to.
    private static readonly string[] Tables =
    [
        "conn.Connection", "data.DataSet", "pipe.Pipeline", "transform.Transformation", "catalog.Description",
        "conn.SqliteConnectionConfiguration", "conn.SqliteConnectionProperty",
        "data.CompoundDataSetConfiguration", "data.FederatedDataSetConfiguration", "data.SimpleDataSetConfiguration",
        "data.DataSetAggregate", "data.DataSetField", "data.DataSetFilter", "data.DataSetKeyField", "data.DataSetSource", "data.DataSetFieldMapping", "data.DataSetFieldValueMap",
        "transform.FilterTransformationConfiguration",
        "pipe.GraphPipelineConfiguration",
        "pipe.PipelineComponent", "pipe.PipelineDroppedOutput", "pipe.PipelineIntendedFlow", "pipe.PipelineLink", "pipe.PipelineOutput", "pipe.PipelineParameter", "pipe.PipelineVariable",
        "pipe.PipelineComponentColumn", "pipe.PipelineComponentField", "pipe.PipelineComponentParameter", "pipe.PipelineComponentSetting", "pipe.PipelineComponentSettingBinding",
        "pipe.PipelineComponentSplitOutput", "pipe.PipelineComponentValueSource", "pipe.PipelineComponentValueSourceColumn", "pipe.PipelineComponentFieldTransformation",
        "pipe.PipelineTransform", "pipe.PipelineTransformAggregation", "pipe.PipelineTransformCalculation", "pipe.PipelineTransformCheck", "pipe.PipelineTransformComputeInput",
        "pipe.PipelineTransformComputeOutput", "pipe.PipelineTransformComputeScalar", "pipe.PipelineTransformComputeTable", "pipe.PipelineTransformGroupByField",
        "pipe.PipelineTransformLookup", "pipe.PipelineTransformSortField",
        "app.TenantApp", "app.AppResource", "workspace.Workspace", "workspace.WorkspaceConfiguration", "workspace.WorkspaceResource", "workspace.WorkspaceItemType",
        "workflow.Evaluation", "workflow.EvaluationRule", "workflow.EvaluationFilterGroup", "workflow.EvaluationFilterCondition",
        "workflow.ScheduleFailsEvaluationConfiguration", "pipe.PipelineEvaluation", "pipe.PipelineComponentEvaluation",
    ];

    private IDataStore? _store;

    // ConfigurationDb reads row versions (FDW-9487).
    protected override IReadOnlyList<string> DatabaseOptions(string database)
        => [$"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE"];

    protected override IEnumerable<string> ScriptFiles()
        => Schemas.Concat(Tables).Select(script => Path.Combine(System.AppContext.BaseDirectory, "ScopedTables", $"{script}.sql"));

    internal async Task<IDataStore> Store()
    {
        if (_store is { } built) return built;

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
                // A workspace's links and item types hold its durable id, so no foreign key of the database shows them. The table declares the workspace as their owner (FdwOwner).
                if (table is "WorkspaceResource" or "WorkspaceItemType")
                {
                    var workspace = Owned(table, "WorkspaceConfiguration_Logical", "WorkspaceConfigurationId");
                    workspace.IsOwner = true;
                    owners = owners.Append(workspace);
                }

                // An evaluation's rules and links hold the Ids of what they hang from, not its row.
                if (table is "PipelineEvaluation" or "PipelineComponentEvaluation")
                    owners = [];
                if (table is "EvaluationRule")
                {
                    var evaluation = Owned(table, "Evaluation_Logical", "EvaluationId");
                    evaluation.IsOwner = true;
                    owners = [evaluation];
                }

                containers.Add(await Container(tables.Key, table, [Key($"PK_{table}", "Physical", "RowId"), Key($"PK_{table}_Logical", "Logical", "Id"), .. owners]));
            }

            paths.Add(new DataPathConfiguration { Name = tables.Key, PathValue = tables.Key, Containers = containers });
        }

        var builder = new UsersTableStoreBuilder();
        var configured = builder.Configure(new DataStoreImplementationConfiguration
        {
            ConnectionId = System.Guid.NewGuid(),
            Id = System.Guid.CreateVersion7(),
            Name = StoreName,
            Paths = paths,
        });
        configured.IsSuccess.ShouldBeTrue(configured.CurrentMessage);

        var store = await builder.Build(TestContext.Current.CancellationToken);
        _store = store.ShouldHaveSucceeded();
        return _store;
    }
}
