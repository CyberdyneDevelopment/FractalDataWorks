using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The fix runner writes the list of a member that returns <c>Cancelled.From(...)</c> (FDW-6062): a cancel adds no failure code, so
/// such a member is written with the codes of its other returns, and is never left unwritten as "calls Cancelled.From, which is not followed".
/// </summary>
public sealed class CancelledReturnSolverTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header;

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
    public async Task AMemberThatOnlyCancelsIsWrittenWithAnEmptyList()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public Result Stop(ILogger logger) => new Result(Cancelled.From(OrderLog.Silent(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACancelFromTheCancelledCodeIsWrittenTheSameWay()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public Result<int> Stop() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>();
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberThatCancelsOrFailsIsWrittenWithTheFailureOnly()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public Result<int> Run(bool stopped, ILogger logger) =>
                    stopped ? new Result<int>(Cancelled.From(OrderLog.Silent(logger))) : new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACancelIsNeitherABlockerNorAReason()
    {
        var run = (await Members(Header + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Cancelled.From(OrderLog.Silent(logger)));
            }
            """)).Single(member => member.Name.Contains("Service.Run", StringComparison.Ordinal));

        Assert.True(run.Written);
        Assert.Empty(run.Detail);
    }

    private async Task<string> Fixed(string source)
    {
        var changed = await ResultCodeSolverTests.FixAll(await Build(source), TestContext.Current.CancellationToken);
        return await SolverFixture.TextOf(changed, "App");
    }

    private async Task<IReadOnlyList<ResultCodeFixMember>> Members(string source) =>
        await SolverFixture.Members(await Build(source), ContractMemberPolicy.Write);

    private async Task<Solution> Build(string source)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("App", "App", source));
    }
}
