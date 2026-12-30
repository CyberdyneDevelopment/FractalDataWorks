using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Options;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The three domains of the scope tests, over the scratch database.</summary>
internal static class ScopedDomains
{
    public static (string Domain, string Implementation) Tables(string kind) => kind switch
    {
        "DataSet" => ("data.DataSet", "data.SimpleDataSetConfiguration"),
        "Pipeline" => ("pipe.Pipeline", "pipe.GraphPipelineConfiguration"),
        "Connection" => ("conn.Connection", "conn.SqliteConnectionConfiguration"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Runs a write that is refused, and checks that every version of the domain's rows, of its implementation's rows and of the links is as it was.</summary>
    public static async Task ChangesNothing(ScopedDomainsFixture fixture, string kind, Func<Task<Result>> write)
    {
        var before = await State(fixture, kind);
        (await write()).IsFailure.ShouldBeTrue();
        (await State(fixture, kind)).ShouldBe(before);
    }

    /// <summary>A contract whose calls that answer a plain result succeed.</summary>
    public static IConnectionPurposeGate AnsweringPurposes()
    {
        var mock = new Mock<IConnectionPurposeGate>();
        mock.SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        mock.As<IConnectionNameGate>().SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        return mock.Object;
    }

    public static T Answering<T>()
        where T : class
    {
        var mock = new Mock<T>();
        mock.SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        return mock.Object;
    }

    private static async Task<IReadOnlyList<string>> State(ScopedDomainsFixture fixture, string kind)
    {
        var (domainTable, implementationTable) = Tables(kind);
        var rows = await fixture.Rows(
            $"SELECT CONCAT('d', RowId, ' ', Id, ' ', [Name], ' ', OrganizationId, ' ', IsCurrent, IsDeleted) AS Line FROM {domainTable} "
            + $"UNION ALL SELECT CONCAT('i', RowId, ' ', IsCurrent, IsDeleted) FROM {implementationTable} "
            + "UNION ALL SELECT CONCAT('w', RowId, ' ', IsCurrent, IsDeleted) FROM workspace.WorkspaceResource "
            + "UNION ALL SELECT CONCAT('a', RowId, ' ', IsCurrent, IsDeleted) FROM app.AppResource ORDER BY Line");
        return [.. rows.Select(row => (string)row["Line"]!)];
    }

    /// <summary>One domain over the scratch database, for a caller who acts in a tenant.</summary>
    public static async Task<IScopedDomain> Of(
        ScopedDomainsFixture fixture, string kind, Guid tenant, IConfigurationPlacement placement, IConfigurationAppLinks links,
        DataSetOwner? dataSetOwner = null)
    {
        fixture.RequireDatabase();
        const string store = ScopedDomainsFixture.StoreName;
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), () => fixture.OpenIn(tenant)) { ActiveTenant = tenant };
        var writer = Writer();
        var reader = Reader();
        var queries = Queries();

        switch (kind)
        {
            case "DataSet":
                var dataSets = new DataSetConfigurationProvider(
                    NullLogger<DataSetConfigurationProvider>.Instance, gateway, store, "data", "DataSet", placement, writer, reader, queries,
                    Mock.Of<ITransformationAttachmentProvider>(), new Lazy<IDataStoreConfigurationProvider>(() => Mock.Of<IDataStoreConfigurationProvider>()), links);
                dataSets.Register("Simple", new SimpleDataSetConfigurationProvider(
                    NullLogger<SimpleDataSetConfigurationProvider>.Instance, gateway, store, "data", "SimpleDataSetConfiguration"));
                return new ScopedDomain<IDataSetImplementationConfiguration>(dataSets, "DataSet", "Simple", organization => DataSet(organization, dataSetOwner));
            case "Pipeline":
                return new ScopedDomain<IPipelineImplementationConfiguration>(Pipelines(gateway, placement, links), "Pipeline", "Graph", Pipeline);
            default:
                return new ScopedDomain<IConnectionImplementationConfiguration>(
                    Connections(gateway, placement, links, new Lazy<IConnectionPurposeGate>(AnsweringPurposes)), "Connection", "Sqlite", Connection);
        }
    }

    /// <summary>The connection domain's provider, with its Sqlite implementation.</summary>
    public static ConnectionConfigurationProvider Connections(
        SqlServerConfigurationGateway gateway, IConfigurationPlacement placement, IConfigurationAppLinks links, Lazy<IConnectionPurposeGate> purposes)
    {
        var connections = new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "conn", "Connection", new Lazy<IConfigurationPlacement>(() => placement), Writer(),
            Queries(), links, purposes);
        connections.Register("Sqlite", new SqliteSettings(gateway));
        return connections;
    }

    /// <summary>The pipeline domain's provider, with its Graph implementation.</summary>
    public static PipelineServiceConfigurationProvider Pipelines(SqlServerConfigurationGateway gateway, IConfigurationPlacement placement, IConfigurationAppLinks links)
    {
        var pipelines = new PipelineServiceConfigurationProvider(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "pipe", "Pipeline", placement, Writer(), Reader(), Queries(), [], links,
            Mock.Of<Fdw.Services.Pipelines.IPipelineChangeRight>(right =>
                right.MayCreate(It.IsAny<Fdw.Services.Configuration.IConfigurationPlacement>(), It.IsAny<Fdw.Services.Configuration.PlacementRequest>(), It.IsAny<System.Threading.CancellationToken>())
                    == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())
                && right.MayChange(It.IsAny<System.Guid>(), It.IsAny<string>(), It.IsAny<System.Collections.Generic.IReadOnlyCollection<string?>>(), It.IsAny<System.Threading.CancellationToken>())
                    == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())));
        pipelines.Register("Graph", new GraphPipelineConfigurationProvider(
            NullLogger<GraphPipelineConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "pipe", "GraphPipelineConfiguration"));
        return pipelines;
    }

    private static SimpleDataSetConfiguration DataSet(Guid? organization, DataSetOwner? stated)
    {
        var made = new SimpleDataSetConfiguration { Version = "1.0", RecordTypeName = "Row" };
        if (stated is not null)
            DataSetOwners.Set(made, stated);
        else if (organization is { } owner)
            DataSetOwners.Set(made, new DataSetOwner(DataOptionOwnerKinds.Organization.Name, owner));
        return made;
    }

    private static GraphPipelineConfiguration Pipeline(Guid? organization)
        => new() { IsEnabled = true, LinkCapacity = 1, MaxParallelRuns = 1, OverflowBehavior = "Refuse", OrganizationId = organization };

    private static SqliteConnectionConfiguration Connection(Guid? organization) => new()
    {
        DataSource = "warehouse.db",
        Mode = "ReadWriteCreate",
        Cache = "Default",
        ForeignKeys = true,
        AuthenticationType = "None",
        SchemaDiscovery = "None",
        OrganizationId = organization,
    };

    internal static IDescriptionWriter Writer()
    {
        var writer = new Mock<IDescriptionWriter>();
        writer.SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(Result<string>.Succeeded("en-US"));
        return writer.Object;
    }

    internal static IDescriptionReader Reader()
    {
        var reader = new Mock<IDescriptionReader>();
        reader.SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        return reader.Object;
    }

    // A page joins each member's own description to its row; none is written here, so the join finds none.
    internal static IDescriptionQueries Queries()
    {
        var queries = new Mock<IDescriptionQueries>();
        queries.SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        queries
            .Setup(q => q.OwnText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string type, string key, CancellationToken _) => Result<IJoinExpression>.Succeeded(new JoinExpression
            {
                TargetContainerName = "Description",
                JoinType = "Left",
                JoinConditions = [(key, "ThingId")],
                Gathered = new GatheredRows
                {
                    Alias = "OwnDescription",
                    Filter = new FilterCondition { PropertyName = "DescriptionType", Operator = FilterOperators.ByName("Equal"), Value = type },
                    OrderField = "Ordinal",
                    TextField = "Text",
                },
            }));
        return queries.Object;
    }

    private sealed class SqliteSettings(IConfigurationGatewayProvider gateways)
        : ImplementationProviderBase<SqliteConnectionConfiguration, IConnectionImplementationConfiguration>(
            NullLogger<SqliteSettings>.Instance, gateways, ScopedDomainsFixture.StoreName, "conn", "SqliteConnectionConfiguration");
}
