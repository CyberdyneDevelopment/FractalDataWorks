using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-10312: a Simple data set over a source that does not filter (its predicate pushdown setting is off) asks it without the filter and cuts the rows
/// itself, so the answer never holds a row the filter leaves out.
/// </summary>
public sealed class SourceThatDoesNotFilterTests
{
    private static readonly Guid ConnectionId = Guid.Parse("55555555-0000-0000-0000-000000000001");

    private static readonly string[] SourceFields = ["team_id", "team_name", "conf"];

    // Eight teams as the source holds them, in no useful order: the even ones are AFC.
    private static List<IReadOnlyDictionary<string, object?>> Teams() =>
        [.. new[] { 8, 3, 6, 1, 4, 7, 2, 5 }.Select(id => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["team_id"] = id, ["team_name"] = $"t{id}", ["conf"] = id % 2 == 0 ? "AFC" : "NFC",
        })];

    private static FilterExpression Conference(string value) =>
        new() { Root = new FilterCondition { PropertyName = "Conference", Operator = FilterOperators.ByName("Equal"), Value = value } };

    // The data set "Teams" over one source whose setting is off; its connection hands out every row whatever it is asked, or opens no cursor.
    private static (DataSetExecutionContext Context, List<IDataCommand> Asked) Context(
        List<IReadOnlyDictionary<string, object?>>? rows, string[] fields, string[] returned, params DataSetFilterConditionConfiguration[] filters)
    {
        var container = new Mock<IDataContainer> { DefaultValue = DefaultValue.Mock };
        container.Setup(c => c.Parent.Store.ConnectionId).Returns(ConnectionId);
        container.Setup(c => c.Schema.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>()))
            .Returns([.. returned.Select(name => Mock.Of<IField>(field => field.Name == name))]);
        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(s => s.Get("Store", "remote", "Team", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataContainer>.Succeeded(container.Object));

        var asked = new List<IDataCommand>();
        var connection = new Mock<IDataConnection>();
        if (rows is not null)
        {
            connection.As<IRecordSourceConnection>()
                .Setup(c => c.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .Callback<IDataCommand, IDataContainer, CancellationToken>((command, _, _) => asked.Add(command))
                .ReturnsAsync(Result<IRecordSource<DataRecord>>.Succeeded(new RowListRecordSource(
                    new RecordSchema([.. fields.Select(name => Mock.Of<Fdw.Data.Abstractions.IDataField>(field => field.Name == name))]), rows)));
        }

        var connections = new Mock<IDataConnectionProvider>();
        connections.Setup(c => c.Get(ConnectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));

        var config = new SimpleDataSetConfiguration
        {
            Name = "Teams",
            Implementation = "Simple",
            Fields =
            [
                new DataSetFieldConfiguration { Name = "Id", Ordinal = 0, IsKey = true },
                new DataSetFieldConfiguration { Name = "Name", Ordinal = 1 },
                new DataSetFieldConfiguration { Name = "Conference", Ordinal = 2 },
            ],
            Sources =
            [
                new DataSetSourceConfiguration
                {
                    Name = "Remote", SourceName = "Remote", DataStoreName = "Store", PathValue = "remote", ContainerName = "Team",
                    SupportsPredicatePushdown = false,
                    Mappings = [Mapping("Id", "team_id"), Mapping("Name", "team_name"), Mapping("Conference", "conf")],
                },
            ],
            Filters = [.. filters],
        };

        return (new DataSetExecutionContext(
            config, connections.Object, stores.Object,
            new PredicatePushdownAnalyzer(NullLogger<PredicatePushdownAnalyzer>.Instance), Resolver(), NullLogger.Instance, new ContainerReader(null, null, null)), asked);
    }

    private static DataSetFieldMappingConfiguration Mapping(string logical, string physical) =>
        new() { Id = Guid.CreateVersion7(), Name = logical, LogicalFieldName = logical, PhysicalFieldName = physical };

    private static FieldMappingTransformationResolver Resolver()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<FieldMappingTransformationConfiguration>>.Succeeded([]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new FieldMappingTransformationResolver(
            gateways.Object,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));
    }

    private static Task<Result<IEnumerable<Dictionary<string, object?>>>> Read(DataSetExecutionContext context, IDataCommand query) =>
        new SimpleDataSetType().Execute<IEnumerable<Dictionary<string, object?>>>(context, query, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFilteredReadAnswersOnlyTheMatchingRowsAndTheSourceIsNotSentTheFilter()
    {
        var (context, asked) = Context(Teams(), SourceFields, SourceFields);

        var read = await Read(context, new QueryCommand<IDataRow> { Filter = Conference("AFC") });

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().ShouldNotBeNull().Select(row => row["Name"]).ShouldBe(["t8", "t6", "t4", "t2"], ignoreOrder: true);
        asked.ShouldHaveSingleItem().ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APageIsAPageOfTheMatchingRowsInTheDataSetsKeyOrder()
    {
        var (context, asked) = Context(Teams(), SourceFields, SourceFields);

        var read = await Read(context, new QueryCommand<IDataRow> { Filter = Conference("AFC"), Paging = new PagingExpression { Skip = 2, Take = 2 } });

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().ShouldNotBeNull().Select(row => row["Name"]).ShouldBe(["t6", "t8"]);
        asked.ShouldHaveSingleItem().ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Paging.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheDataSetsOwnFilterCutsAReadThatStatesNone()
    {
        var (context, _) = Context(
            Teams(), SourceFields, SourceFields,
            new DataSetFilterConditionConfiguration { FieldName = "Conference", Operator = "Equal", Value = "NFC", DataType = "String", Ordinal = 0 });

        var read = await Read(context, new QueryCommand<IDataRow>());

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().ShouldNotBeNull().Select(row => row["Conference"]).Distinct().ShouldBe(["NFC"]);
        read.ShouldHaveSucceeded().Count().ShouldBe(4);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFieldAReadDoesNotReturnIsAskedForFilteredOnAndCutOff()
    {
        var (context, asked) = Context(Teams(), SourceFields, returned: ["team_id", "team_name"]);

        var read = await Read(context, new QueryCommand<IDataRow> { Filter = Conference("AFC") });

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        var rows = read.ShouldHaveSucceeded().ShouldNotBeNull().ToList();
        rows.Count.ShouldBe(4);
        rows.ShouldAllBe(row => !row.ContainsKey("Conference") && !row.ContainsKey("conf"));
        asked.ShouldHaveSingleItem().ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().ReturnedDatumTypes.Count.ShouldBe(Fdw.Schema.DatumTypes.All().Count());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStreamHandsOutOnlyTheMatchingRows()
    {
        var (context, asked) = Context(Teams(), SourceFields, SourceFields);

        var opened = await new SimpleDataSetType().OpenStream(
            context, new QueryCommand<IDataRow> { Filter = Conference("AFC") }, batchSize: 3, TestContext.Current.CancellationToken);

        opened.IsSuccess.ShouldBeTrue(opened.CurrentMessage);
        var names = new List<object?>();
        await foreach (var record in opened.ShouldHaveSucceeded().ShouldNotBeNull().Read(TestContext.Current.CancellationToken))
        {
            record.IsSuccess.ShouldBeTrue(record.CurrentMessage);
            names.Add(record.ShouldHaveSucceeded()["Name"]);
        }

        names.ShouldBe(["t8", "t6", "t4", "t2"]);
        asked.ShouldHaveSingleItem().ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFilteredReadWithAGroupingIsRefusedAndTheSourceIsNotAsked()
    {
        var (context, asked) = Context(Teams(), SourceFields, SourceFields);

        var read = await Read(context, new QueryCommand<IDataRow>
        {
            Filter = Conference("AFC"),
            Aggregation = new AggregationExpression
            {
                GroupByFields = ["Conference"],
                Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { ["Teams"] = "COUNT(*)" },
            },
        });

        read.IsFailure.ShouldBeTrue();
        read.FailureResultCode().ShouldBe(20005, "DataSetNotGroupable");
        asked.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFilterOnAFieldTheRowsLackIsRefusedAndNeverAnswersAnEmptySet()
    {
        var withoutConference = Teams().ConvertAll(row => (IReadOnlyDictionary<string, object?>)row.Where(v => !string.Equals(v.Key, "conf", StringComparison.Ordinal)).ToDictionary(v => v.Key, v => v.Value));
        var (context, _) = Context(withoutConference, ["team_id", "team_name"], ["team_id", "team_name"]);

        var read = await Read(context, new QueryCommand<IDataRow> { Filter = Conference("AFC") });

        read.IsFailure.ShouldBeTrue();
        read.FailureResultCode().ShouldBe(20016, "DataSetNotFilterable");
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("conf");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFilteredReadOverAConnectionThatOpensNoCursorIsRefused()
    {
        var (context, _) = Context(rows: null, SourceFields, SourceFields);

        var read = await Read(context, new QueryCommand<IDataRow> { Filter = Conference("AFC") });

        read.IsFailure.ShouldBeTrue();
        read.FailureResultCode().ShouldBe(20016, "DataSetNotFilterable");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task MoreMatchingRowsThanTheCapFailTheReadAndAreNeverCut()
    {
        var cap = DataGatewayServiceTypes.UnpagedDataSetRowCap;
        var many = Enumerable.Range(0, cap + 1)
            .Select(id => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["team_id"] = id, ["team_name"] = "t", ["conf"] = "AFC" }).ToList();
        var (context, _) = Context(many, SourceFields, SourceFields);

        var read = await Read(context, new QueryCommand<IDataRow> { Filter = Conference("AFC") });

        read.IsFailure.ShouldBeTrue();
        read.FailureResultCode().ShouldBe(20013, "UnpagedDataSetOverRowCap");
    }
}
