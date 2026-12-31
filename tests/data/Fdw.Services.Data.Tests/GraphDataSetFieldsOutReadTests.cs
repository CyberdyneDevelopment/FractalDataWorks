using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Results;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8516: a read of a Graph data set answers its fields out. Each field takes the value of the output field that feeds it and is laid out under its own
/// name, so a field fed under another name is neither missing nor null, and a field the feed cannot supply is refused by name, never dropped.
/// </summary>
public sealed class GraphDataSetFieldsOutReadTests
{
    private const string End = "join1";

    private static DataSetExecutionContext Context(IDataSetImplementationConfiguration config, IGraphDataSetRunner runner)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        return new DataSetExecutionContext(
            config,
            new Mock<IDataConnectionProvider>().Object,
            new Mock<IDataStoreProvider>().Object,
            new PredicatePushdownAnalyzer(NullLogger<PredicatePushdownAnalyzer>.Instance),
            new FieldMappingTransformationResolver(
                gateways.Object,
                new TransformationConfigurationProvider(
                    NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                    TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())))),
            NullLogger.Instance, new ContainerReader(null, null, null),
            new Mock<IDataGateway>().Object,
            runner);
    }

    private static GraphDataSetFieldConfiguration Field(string name, int ordinal, string? feed, string component = End) =>
        new() { Id = Guid.NewGuid(), Name = name, Ordinal = ordinal, TypeName = "String", FedByComponent = feed is null ? null : component, FedByField = feed };

    private static GraphDataSetConfiguration Graph(params GraphDataSetFieldConfiguration[] fields)
    {
        var graph = new GraphDataSetConfiguration { Name = "Renamed", Implementation = "Graph", FieldsOutComponent = End, FieldsOutOutput = "output", GraphFields = [.. fields] };
        graph.Components.Add(new GraphDataSetComponentConfiguration { Name = End, ComponentType = "MergeJoin" });
        return graph;
    }

    private static IGraphDataSetRunner Runs(params Dictionary<string, object?>[] rows)
    {
        var runner = new Mock<IGraphDataSetRunner>();
        runner.Setup(r => r.Read(It.IsAny<IDataGateway>(), It.IsAny<IGraphDataSetConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDictionary<string, object?>>>.Succeeded([.. rows.Select(row => (IDictionary<string, object?>)row)]));
        return runner.Object;
    }

    private static Dictionary<string, object?> Row(params (string Name, object? Value)[] values) =>
        new(values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal), StringComparer.Ordinal);

    private static Task<Result<IEnumerable<Dictionary<string, object?>>>> Read(GraphDataSetConfiguration graph, IGraphDataSetRunner runner, IDataCommand? command = null) =>
        new GraphDataSetType().Execute<IEnumerable<Dictionary<string, object?>>>(
            Context(graph, runner), command ?? new QueryCommand<Dictionary<string, object?>>(), TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task AFieldFedUnderAnotherNameIsAnsweredUnderItsOwnName()
    {
        var graph = Graph(Field("LId", 0, "Id"), Field("LV", 1, "LV"), Field("RV", 2, "Right_RV"));
        var runner = Runs(Row(("Id", 1), ("LV", "L1a"), ("Right_RV", "R1a")), Row(("Id", 5), ("LV", "L4d"), ("Right_RV", "R4d")));

        var result = await Read(graph, runner);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(row => string.Join(",", row.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}")))
            .ShouldBe(["LId=1,LV=L1a,RV=R1a", "LId=5,LV=L4d,RV=R4d"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task ARowHoldsExactlyTheFieldsOutNotTheOutputColumnsTheyAreFedFrom()
    {
        var graph = Graph(Field("LId", 0, "Id"));
        var runner = Runs(Row(("Id", 1), ("LV", "L1a")));

        var result = await Read(graph, runner);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Single().Keys.ShouldBe(["LId"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task ADataSetThatFedEveryFieldUnderItsOwnNameAnswersTheSameRowsAsBefore()
    {
        var graph = Graph(Field("Id", 0, "Id"), Field("LV", 1, "LV"));
        var runner = Runs(Row(("Id", 1), ("LV", "L1a")), Row(("Id", 2), ("LV", null)));

        var result = await Read(graph, runner);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(row => $"{row["Id"]}|{row["LV"]}").ShouldBe(["1|L1a", "2|"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task TheCallersFilterOrderAndPageAreAppliedToTheFieldsOutByTheirOwnNames()
    {
        var graph = Graph(Field("LId", 0, "Id"));
        var runner = Runs(Row(("Id", 5)), Row(("Id", 1)), Row(("Id", 4)), Row(("Id", 2)), Row(("Id", 3)));
        var command = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression { Root = new FilterCondition { PropertyName = "LId", Operator = FilterOperators.ByName("GreaterThan"), Value = 1 } },
            Ordering = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = "LId", Direction = SortDirections.ByName("Descending") }] },
            Paging = new PagingExpression { Skip = 1, Take = 2 },
        };

        var result = await Read(graph, runner, command);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(row => (int)row["LId"]!).ShouldBe([4, 3]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task AFeedFoundUnderAnotherCaseIsReadAsTheOutputFieldItNames()
    {
        var graph = Graph(Field("LId", 0, "id"));
        var runner = Runs(Row(("Id", 1)));

        var result = await Read(graph, runner);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Single()["LId"].ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task AFeedFieldTheOutputDoesNotCarryIsRefusedByNameAndAnswersNoRows()
    {
        var graph = Graph(Field("LId", 0, "NoSuchField"));
        var runner = Runs(Row(("Id", 1)));

        var result = await Read(graph, runner);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetFedFieldMissingCode>();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("NoSuchField");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task AFieldOutNothingFeedsIsRefusedByNameInABoundGraph()
    {
        var graph = Graph(Field("LId", 0, "Id"), Field("Orphan", 1, null));
        var runner = Runs(Row(("Id", 1)));

        var result = await Read(graph, runner);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetFieldOutUnfedCode>();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Orphan");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task AFieldFedByAnotherComponentThanTheFieldsOutOneIsRefusedByName()
    {
        var graph = Graph(Field("LId", 0, "Id", "elsewhere"));
        var runner = Runs(Row(("Id", 1)));

        var result = await Read(graph, runner);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetFieldFedByElsewhereCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8516")]
    public async Task AFieldOutThatIsDeletedOrNotCurrentIsNotAnswered()
    {
        var deleted = Field("Old", 1, "Gone");
        deleted.IsDeleted = true;
        var graph = Graph(Field("LId", 0, "Id"), deleted);
        var runner = Runs(Row(("Id", 1)));

        var result = await Read(graph, runner);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Single().Keys.ShouldBe(["LId"]);
    }

    private static QueryCommand<Dictionary<string, object?>> Asking(string filterField, string orderField) => new()
    {
        Filter = new FilterExpression { Root = new FilterCondition { PropertyName = filterField, Operator = FilterOperators.ByName("Equal"), Value = 1 } },
        Ordering = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = orderField, Direction = SortDirections.ByName("Ascending") }] },
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8658")]
    public async Task AFilterOnAnOutputColumnThatIsNotAFieldOutIsRefusedByNameNotAnsweredAsNoRows()
    {
        var graph = Graph(Field("LId", 0, "Id"));
        var runner = Runs(Row(("Id", 1), ("Hidden", 1)));

        var result = await Read(graph, runner, Asking("Hidden", "LId"));

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetFieldNotFoundCode>();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Hidden");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8658")]
    public async Task AnOrderOnAnOutputColumnThatIsNotAFieldOutIsRefusedByName()
    {
        var graph = Graph(Field("LId", 0, "Id"));
        var runner = Runs(Row(("Id", 1), ("Hidden", 1)));

        var result = await Read(graph, runner, Asking("LId", "Hidden"));

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetFieldNotFoundCode>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8658")]
    public async Task AFilterAndAnOrderOnFieldsOutAreAnsweredInAnyCase()
    {
        var graph = Graph(Field("LId", 0, "Id"));
        var runner = Runs(Row(("Id", 2)), Row(("Id", 1)));

        var result = await Read(graph, runner, Asking("lid", "LID"));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(row => (int)row["LId"]!).ShouldBe([1]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8658")]
    public async Task ACalculatedFieldIsAnsweredFromTheOutputColumnOfItsOwnName()
    {
        var calculated = new GraphDataSetFieldConfiguration { Id = Guid.NewGuid(), Name = "Total", Ordinal = 1, TypeName = "Decimal", CalculationName = "SumOfParts" };
        var graph = Graph(Field("LId", 0, "Id"), calculated);
        var runner = Runs(Row(("Id", 1), ("Total", 7)));

        var result = await Read(graph, runner);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Single().OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}").ShouldBe(["LId=1", "Total=7"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8658")]
    public async Task ACalculatedFieldTheOutputDoesNotCarryIsRefusedNamingItNotLeftOut()
    {
        var calculated = new GraphDataSetFieldConfiguration { Id = Guid.NewGuid(), Name = "Total", Ordinal = 1, TypeName = "Decimal", CalculationName = "SumOfParts" };
        var graph = Graph(Field("LId", 0, "Id"), calculated);
        var runner = Runs(Row(("Id", 1)));

        var result = await Read(graph, runner);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<GraphDataSetFedFieldMissingCode>();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Total");
    }
}
