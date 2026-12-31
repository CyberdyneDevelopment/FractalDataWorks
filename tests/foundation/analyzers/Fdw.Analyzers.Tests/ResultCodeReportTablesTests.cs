using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// What a person who decides a contract, or files a conversion story, reads in the report (FDW-5806): of the FDW members in a printed root's
/// chain how many have evidence and the bands that evidence gives so far, and for a return the reading cannot follow the file, the line and
/// the value that stopped it.
/// </summary>
public sealed class ResultCodeReportTablesTests : IDisposable
{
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
    public async Task APrintedRootShowsHowManyOfItsMembersHaveEvidenceAndTheBandsTheyGiveSoFar()
    {
        var members = await PrintedMembers();

        var root = members.Single(member => member.Name.Contains("IRunner.Go", StringComparison.Ordinal));
        Assert.False(root.Written);
        Assert.Equal(ResultCodeFixBlocker.ContractMemberPrintedOnly, root.Blocker);
        Assert.Equal(1, root.EvidenceKnown);
        Assert.Equal(2, root.EvidenceTotal);
        Assert.Equal("20000-29999;90000-99999", root.BandsSoFar);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberThatIsNotAContractRootCarriesNoEvidenceCount()
    {
        var members = await PrintedMembers();

        var implementation = members.Single(member => member.Name.Contains("Named.Go", StringComparison.Ordinal));
        Assert.Equal(0, implementation.EvidenceTotal);
        Assert.Null(implementation.BandsSoFar);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AClosedWorldRootShowsHowMuchOfItsChainHasEvidenceAndNoBands()
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", ResultCodeSolverTests.Header + """
                using Fdw.Results.Abstractions;

                internal interface IClosed
                {
                    Result<int> Go(ILogger logger);
                }

                internal class Only : IClosed
                {
                    private readonly IResultCode _code = null!;

                    public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(_code));
                }
                """));

        var root = (await SolverFixture.Members(solution, ContractMemberPolicy.Print)).Single(member => member.Kind == ResultCodeFixMemberKind.Interface && member.Name.Contains("IClosed.", StringComparison.Ordinal));

        // The one implementation cannot be followed (a Failure of a result code), so the root stays unwritten and shows what is known: k of n.
        Assert.False(root.Written);
        Assert.Equal(1, root.Implementations);
        Assert.Equal(1, root.EvidenceTotal);
        Assert.Equal(0, root.EvidenceKnown);
        Assert.Null(root.BandsSoFar);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFailureOfAResultCodeNamesItsLineAndTheValueUsed()
    {
        var members = await PrintedMembers();

        var named = members.Single(member => member.Name.Contains("Named.Go", StringComparison.Ordinal));
        Assert.Equal(ResultCodeFixBlocker.ReturnCannotBeFollowed, named.Blocker);
        var site = Assert.Single(named.Sites);
        Assert.Matches(new Regex(@":\d+: returns Failure of the field '_code', whose code is not followed", RegexOptions.None, TimeSpan.FromSeconds(5)), site);
    }

    private async Task<IReadOnlyList<ResultCodeFixMember>> PrintedMembers()
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", ResultCodeSolverTests.Header + """
                using Fdw.Results.Abstractions;

                public interface IRunner
                {
                    Result<int> Go(ILogger logger);
                }

                public class Refusing : IRunner
                {
                    public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                public class Named : IRunner
                {
                    private readonly IResultCode _code = null!;

                    public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(_code));
                }
                """));
        return await SolverFixture.Members(solution, ContractMemberPolicy.Print);
    }
}
