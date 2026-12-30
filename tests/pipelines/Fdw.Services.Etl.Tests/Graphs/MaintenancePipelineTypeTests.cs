using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.Logging.Abstractions;
using static Fdw.Services.Etl.Tests.Graphs.GraphTestKit;

namespace Fdw.Services.Etl.Tests.Graphs;

/// <summary>
/// FDW-10371: the Maintenance pipeline type is a third closing of the graph pipeline type, queued as Graph is, and each graph pipeline type takes only its own
/// components: Maintenance none that moves rows, Graph and Interactive no maintenance step. A graph with a component its type does not take is a problem of that
/// component, wherever it sits, so the save, the draft and the run refuse it.
/// </summary>
[Trait("Category", "Etl.FDW10371")]
public sealed class MaintenancePipelineTypeTests
{
    private const string NotTaken = "does not take";

    private static GraphPipelineConfiguration Of(string implementation, GraphPipelineConfiguration graph)
    {
        graph.Implementation = implementation;
        return graph;
    }

    private static IGraphPipelineType Type(string name) => PipelineTypes.ByName(name).ShouldBeAssignableTo<IGraphPipelineType>().ShouldNotBeNull();

    private static List<GraphProblem> NotAdmitted(GraphPipelineConfiguration graph) =>
        [.. GraphShapeValidator.Problems(graph, NullLogger<MaintenancePipelineTypeTests>.Instance).Where(problem => problem.Reason.Contains(NotTaken, StringComparison.Ordinal))];

    private static PipelineVariableConfiguration Counter() => new() { Name = "count", DataType = "Int32", ValueText = "0" };

    [Fact]
    [Trait("Priority", "P0")]
    public void MaintenanceIsAQueuedGraphPipelineTypeThatRequiresNothingAndNoPerson()
    {
        var type = PipelineTypes.ByName("Maintenance");

        type.ShouldBeOfType<MaintenancePipelineType>();
        type.RunModeName.ShouldBe(PipelineTypes.ByName("Graph").RunModeName);
        type.ConfigurationType.ShouldBe(typeof(GraphPipelineConfiguration));
        type.ConfigurationRequirements.ShouldBeEmpty();
        type.RequiresPerson.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void MaintenanceTakesEveryComponentThatMovesNoRowsAndNoOther()
    {
        foreach (var kind in ComponentTypes.All())
        {
            Type("Maintenance").Admits(kind).ShouldBe(kind.IsAction, kind.Name);
        }

        Type("Maintenance").Admits(new TidyComponentType()).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Graph")]
    [InlineData("Interactive")]
    [Trait("Priority", "P0")]
    public void TheOtherTypesTakeEveryComponentButAMaintenanceStep(string name)
    {
        foreach (var kind in ComponentTypes.All())
        {
            Type(name).Admits(kind).ShouldBe(kind is not IMaintenanceComponentType, kind.Name);
        }

        Type(name).Admits(new TidyComponentType()).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AMaintenancePipelineWithASourceAndAToolIsRefusedOnceForEach()
    {
        var problems = NotAdmitted(Of("Maintenance", Steps(SourceFlow("orders"))));

        problems.Select(problem => string.Join('/', problem.Path)).ShouldBe(["components/orders-src", "components/orders-map"], ignoreOrder: true);
        problems.ShouldAllBe(problem => problem.Reason.Contains("Maintenance", StringComparison.Ordinal));
        GraphShapeValidator.Validate(Of("Maintenance", Steps(SourceFlow("orders"))), NullLogger<MaintenancePipelineTypeTests>.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AComponentInTheBodyOfALoopIsJudgedToo()
    {
        var graph = Of("Maintenance", Steps(ForLoop("rounds", "round", 1, 3), SourceFlow("orders", parent: "rounds")));

        NotAdmitted(graph).Select(problem => problem.Path[^1]).ShouldBe(["orders-src", "orders-map"], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AMaintenancePipelineOfControlStepsIsSound()
    {
        var graph = Of("Maintenance", Steps(SetVariable("reset", "count", "Int32", "1")));
        graph.Variables.Add(Counter());

        GraphShapeValidator.Problems(graph, NullLogger<MaintenancePipelineTypeTests>.Instance).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Graph")]
    [InlineData("Interactive")]
    [InlineData("")]
    [Trait("Priority", "P0")]
    public void AGraphOfRowComponentsIsNotRefusedByAnotherTypeNorWhenNoTypeIsStated(string implementation) =>
        NotAdmitted(Of(implementation, Steps(SourceFlow("orders")))).ShouldBeEmpty();

    // A maintenance step of a package outside FDW: it is not an option of the collection here, so only the rule on the type judges it.
    private sealed class TidyComponentType : ComponentTypeBase, IMaintenanceComponentType
    {
        public TidyComponentType()
            : base("Tidy", "Tidy", "Looks after a store in this test.", "Maintenance", holdsComponents: false, [])
        {
        }
    }
}
