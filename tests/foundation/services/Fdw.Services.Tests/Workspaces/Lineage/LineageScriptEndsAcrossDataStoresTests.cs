using System;
using Fdw.Services.Connections;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces.Lineage;

/// <summary>
/// FDW-9967: a SQL step's script draws each table under the data store of the step's connection that holds it.
/// </summary>
public class LineageScriptEndsAcrossDataStoresTests
{
    private static IDataStoreImplementationConfiguration Store(string name, string path, string container)
    {
        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.SetupGet(s => s.Name).Returns(name);
        store.SetupGet(s => s.Implementation).Returns("MsSql");
        store.SetupGet(s => s.Paths).Returns([new DataPathConfiguration { Name = path, PathValue = path, Containers = [new DataContainerConfiguration { Name = container }] }]);
        return store.Object;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EachTableIsDrawnUnderTheDataStoreThatHoldsIt()
    {
        var ends = LineageScriptEnds.Of(
            Guid.CreateVersion7(),
            new GraphScript("load", "Sales", "INSERT INTO sales.Orders (Id) SELECT Id FROM ref.Region"),
            Store("Sales", "sales", "Orders"),
            [Store("Reference", "ref", "Region")],
            NullLogger<LineageScriptEndsAcrossDataStoresTests>.Instance);

        ends.ShouldBe(
        [
            (new PipelineContainerRef("Reference", "ref", "Region"), true),
            (new PipelineContainerRef("Sales", "sales", "Orders"), false),
        ]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ATableTheStepsOwnDataStoreAlsoHoldsIsDrawnUnderTheStepsOwn()
    {
        var ends = LineageScriptEnds.Of(
            Guid.CreateVersion7(),
            new GraphScript("load", "Sales", "SELECT Id FROM ref.Region"),
            Store("Sales", "ref", "Region"),
            [Store("Reference", "ref", "Region")],
            NullLogger<LineageScriptEndsAcrossDataStoresTests>.Instance);

        ends.ShouldBe([(new PipelineContainerRef("Sales", "ref", "Region"), true)]);
    }
}
