using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Etl.Graphs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Scripts;

/// <summary>
/// FDW-9967: a SQL step's script is judged against the catalogs of every data store on its step's connection.
/// </summary>
public sealed class GraphScriptProblemsAcrossDataStoresTests
{
    private static IDataStoreImplementationConfiguration Store(string name, params (string Path, string[] Containers)[] paths)
    {
        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.SetupGet(s => s.Name).Returns(name);
        store.SetupGet(s => s.Implementation).Returns("MsSql");
        store.SetupGet(s => s.WorkingPaths).Returns([]);
        store.SetupGet(s => s.Paths).Returns(paths
            .Select(p => new DataPathConfiguration
            {
                Name = p.Path,
                Containers = p.Containers.Select(table => new DataContainerConfiguration { Name = table }).ToList(),
            })
            .ToList());
        return store.Object;
    }

    private static Task<GraphFindings> Judge(string script, IDataStoreImplementationConfiguration store, params IDataStoreImplementationConfiguration[] others) =>
        GraphScriptProblems.Judge(
            new GraphPipelineConfiguration
            {
                Name = "sales",
                Components = [new PipelineComponentConfiguration { Name = "load", ComponentType = "ExecuteSql", DataStoreName = store.Name, ScriptText = script, Stage = 1 }],
            },
            (_, _) => Task.FromResult<IGenericResult<IDataStoreImplementationConfiguration>>(GenericResult<IDataStoreImplementationConfiguration>.Success(store)),
            (_, _) => Task.FromResult<IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>>(GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success(others)),
            NullLogger.Instance,
            TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AScriptThatUsesTablesOfTwoDataStoresOnOneConnectionHasNoFinding()
    {
        var findings = await Judge(
            "INSERT INTO sales.Orders (Id) SELECT Id FROM ref.Region",
            Store("Sales", ("sales", ["Orders"])),
            Store("Reference", ("ref", ["Region"])));

        findings.Problems.ShouldBeEmpty();
        findings.Warnings.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ATableNoDataStoreOfTheConnectionHoldsIsRefused()
    {
        var findings = await Judge(
            "SELECT Id FROM ref.Country",
            Store("Sales", ("sales", ["Orders"])),
            Store("Reference", ("ref", ["Region"])));

        findings.Problems.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ATableTwoDataStoresBothHoldIsNotAmbiguous()
    {
        var findings = await Judge(
            "SELECT Id FROM Region",
            Store("Sales", ("sales", ["Orders"])),
            Store("Geography", ("ref", ["Region"])),
            Store("Reference", ("ref", ["Region"])));

        findings.Problems.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ASchemalessNameThatIsTwoTablesOnTheConnectionIsRefused()
    {
        var findings = await Judge(
            "SELECT Id FROM Region",
            Store("Sales", ("sales", ["Orders"])),
            Store("Geography", ("geo", ["Region"])),
            Store("Reference", ("ref", ["Region"])));

        findings.Problems.Count.ShouldBe(1);
    }
}
