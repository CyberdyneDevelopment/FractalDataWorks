using System;
using System.Linq;
using Fdw.Services.Etl.Graphs;
using Microsoft.Extensions.Logging.Abstractions;
using static Fdw.Services.Etl.Tests.Graphs.GraphTestKit;

namespace Fdw.Services.Etl.Tests.Graphs;

/// <summary>
/// An abstract pipeline (FDW-8724) is a graph with no components that states what it reads and writes: it saves, a flow is judged by its own rules, flows beside
/// components are refused, and a graph with neither is still refused.
/// </summary>
public sealed class AbstractPipelineTests
{
    private static PipelineIntendedFlowConfiguration Flow(string direction, string targetKind, string? dataSet = null, string? dataStore = null, string? path = null, string? container = null) => new()
    {
        Direction = direction,
        TargetKind = targetKind,
        DataSetName = dataSet,
        DataStoreName = dataStore,
        PathName = path,
        ContainerName = container,
    };

    private static GraphPipelineConfiguration Abstract(params PipelineIntendedFlowConfiguration[] flows)
    {
        var graph = Steps();
        foreach (var flow in flows)
        {
            graph.IntendedFlows.Add(flow);
        }

        return graph;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl.FDW8724")]
    public void AGraphWithNoComponentsAndNoIntendedFlowsHasNothingToRunAndNothingPlanned()
    {
        var problems = GraphShapeValidator.Problems(Abstract(), NullLogger<AbstractPipelineTests>.Instance);

        problems.ShouldHaveSingleItem().Reason.ShouldContain("has no components");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl.FDW8724")]
    public void AGraphWithNoComponentsThatStatesWhatItReadsAndWritesIsSound()
    {
        var graph = Abstract(Flow("Reads", "DataStore", dataStore: "Orders"), Flow("Writes", "DataSet", dataSet: "Summary"), Flow("Reads", "Container", dataStore: "Orders", path: "dbo", container: "Items"));

        GraphShapeValidator.Problems(graph, NullLogger<AbstractPipelineTests>.Instance).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl.FDW8724")]
    public void IntendedFlowsBesideComponentsAreRefusedAsTheirOwnProblem()
    {
        var graph = Graph([DataSetSource("src")], [], new PipelineDroppedOutputConfiguration { ComponentName = "src", OutputName = "output" });
        graph.IntendedFlows.Add(Flow("Reads", "DataStore", dataStore: "Orders"));

        var problems = GraphShapeValidator.Problems(graph, NullLogger<AbstractPipelineTests>.Instance);

        problems.Select(problem => string.Join('/', problem.Path)).ShouldContain("intendedFlows");
    }

    [Theory]
    [InlineData("Sideways", "DataStore", null, "Orders", null, null, "Direction")]
    [InlineData("Reads", "Table", null, "Orders", null, null, "TargetKind")]
    [InlineData("Reads", "DataSet", null, null, null, null, "DataSetName")]
    [InlineData("Reads", "DataStore", "Summary", "Orders", null, null, "DataSetName")]
    [InlineData("Reads", "DataStore", null, null, null, null, "DataStoreName")]
    [InlineData("Reads", "DataStore", null, "Orders", null, "Items", "ContainerName")]
    [InlineData("Reads", "Container", null, "Orders", null, "Items", "PathName")]
    [InlineData("Reads", "Container", null, "Orders", "dbo", null, "ContainerName")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl.FDW8724")]
    public void AFlowThatMissesWhatItsKindNeedsOrNamesWhatItDoesNotTakeIsRefusedAtTheField(
        string direction, string targetKind, string? dataSet, string? dataStore, string? path, string? container, string field)
    {
        var graph = Abstract(Flow(direction, targetKind, dataSet, dataStore, path, container));

        var problems = GraphShapeValidator.Problems(graph, NullLogger<AbstractPipelineTests>.Instance);

        problems.Select(problem => problem.Path[^1]).ShouldContain(field);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl.FDW8724")]
    public void TheDirectionsAndTargetsAreTheCollectionsOptions()
    {
        PipelineFlowDirections.ByName("Reads").PipelineReads.ShouldBeTrue();
        PipelineFlowDirections.ByName("Writes").PipelineReads.ShouldBeFalse();
        PipelineFlowTargets.ByName("Container").NamesContainer.ShouldBeTrue();
        PipelineFlowTargets.ByName("DataSet").NamesDataStore.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl.FDW8724")]
    public void OnlyAGraphPipelineWithNoComponentsIsAbstractForItsType()
    {
        var type = new GraphPipelineType();

        type.IsAbstract(Abstract(Flow("Reads", "DataStore", dataStore: "Orders"))).ShouldBeTrue();
        type.IsAbstract(Graph([DataSetSource("src")], [])).ShouldBeFalse();
    }
}
