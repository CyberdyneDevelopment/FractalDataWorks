using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The fix runner names a message, a result-code and a name parameter a member returns the codes of, and writes each caller with what it hands
/// there (FDW-6170). A name parameter is written with the collection it is looked up in, and a caller that hands a name computed at run time is
/// left unwritten with the reason.
/// </summary>
public sealed class ArgumentKindsSolverTests : IDisposable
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
    public async Task AMessageParameterIsNamedAndItsCallerWrittenWithTheMessagesNumber()
    {
        var text = await Fixed("""
            public class Service
            {
                private static Result<int> Refused(IGenericMessage message) => new Result<int>(Failure.From(message));

                public Result<int> Run(ILogger logger) => Refused(KindLog.Refused(logger));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(message))]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACodeParameterIsNamedAndItsCallerWrittenWithTheCodesNumber()
    {
        var text = await Fixed("""
            public class Service
            {
                private static Result<int> Coded(IResultCode code) => new Result<int>(Failure.From(code));

                public Result<int> Run() => Coded(KindResultCodes.ByName("Missing"));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(code))]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(22001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ANameParameterIsNamedWithItsCollectionAndPassedOnByAStringParameter()
    {
        var text = await Fixed("""
            public class Service
            {
                private static Result<int> Named(string code) => new Result<int>(Failure.From(KindResultCodes.ByName(code)));

                private static Result<int> Passed(string which) => Named(which);

                public Result<int> Run() => Passed("Refused");
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(code), Collection = typeof(KindResultCodes))]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(which), Collection = typeof(KindResultCodes))]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerThatHandsANameComputedAtRunTimeIsLeftUnwritten()
    {
        var members = await SolverFixture.Members(await Build("""
            public class Service
            {
                public Result<int> Run(bool first) => Refusals.Named(first.ToString());
            }
            """), ContractMemberPolicy.Write);

        var run = members.Single(member => member.Name.Contains("Service.Run", StringComparison.Ordinal));
        Assert.False(run.Written);
        Assert.Contains(run.Detail, detail => detail.Contains("hands a name that is not a constant", StringComparison.Ordinal));
    }

    private async Task<string> Fixed(string app)
    {
        var changed = await ResultCodeSolverTests.FixAll(await Build(app), TestContext.Current.CancellationToken);
        return await SolverFixture.TextOf(changed, "App");
    }

    private async Task<Solution> Build(string app)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(
            workspace,
            ("Kinds", "Kinds", ArgumentKindsSources.Library),
            ("App", "App", ArgumentKindsSources.Header + app));
    }
}
