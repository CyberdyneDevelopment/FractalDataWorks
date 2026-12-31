using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The fix runner writes the list of a method that makes a message with no number of its own, and the list of each caller that builds a
/// failure from its message, in one run (FDW-6005), in the same project or across projects, as the bulk translators call
/// <c>SetBasedColumns.Problem</c> in another assembly. A caller of <c>NoValueReason</c> is written with the codes of the result it reads and
/// those Fdw.Results declares for the reader.
/// </summary>
public sealed class MessageHelperSolverTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header;

    private const string Check = """
        public static class Checks
        {
            public static IGenericMessage Problem(bool first, ILogger logger)
            {
                if (first)
                {
                    return OrderLog.Refused(logger);
                }

                return null;
            }
        }
        """;

    private const string Caller = """
        public class Service
        {
            public Result<int> Place(bool first, ILogger logger)
            {
                var problem = Checks.Problem(first, logger);
                if (problem is not null)
                {
                    return new Result<int>(Failure.From(problem));
                }

                return Result<int>.Succeeded(1);
            }
        }
        """;

    private readonly List<AdhocWorkspace> _workspaces = [];

    public void Dispose()
    {
        foreach (var workspace in _workspaces)
        {
            workspace.Dispose();
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACheckAndItsCallerAreWrittenInOneRun()
    {
        var solution = await Build(("Library", ResultCodeSources.Library), ("App", Header + Check + "\n" + Caller));

        var text = await SolverFixture.TextOf(await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken), "App");

        Assert.Equal(2, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACheckInAnotherProjectAndItsCallerAreWrittenInOneRun()
    {
        var solution = await Build(
            ("Library", ResultCodeSources.Library),
            ("Rules", Header + Check),
            ("App", Header + Caller));

        var changed = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);

        Assert.Equal(1, ResultCodeSolverTests.Count(await SolverFixture.TextOf(changed, "Rules"), "[ReturnsResultCodes(21001)]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(await SolverFixture.TextOf(changed, "App"), "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfNoValueReasonIsWrittenWithTheCodesOfItsResultAndOfTheReader()
    {
        var members = await SolverFixture.Members(
            await Build(("Library", ResultCodeSources.Library), ("App", Header + """
                public class Service
                {
                    public Result<int> Place(IOrderService orders)
                    {
                        var placed = orders.Place("order");
                        if (!placed.HasSucceeded(out var value))
                        {
                            return new Result<int>(Failure.From(placed.NoValueReason()));
                        }

                        return Result<int>.Succeeded(value);
                    }
                }
                """)),
            ContractMemberPolicy.Write);

        var place = members.Single(member => member.Name.Contains("Service.Place", StringComparison.Ordinal));
        Assert.True(place.Written);
        Assert.Equal("10010;21001;22001;90001-90002", place.List);
    }

    private async Task<Solution> Build(params (string Name, string Source)[] projects)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(workspace, [.. projects.Select(project => (project.Name, project.Name, project.Source))]);
    }
}
