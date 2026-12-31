using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A failed result built from a number below 20000, the success band and what lies under it, is never written into a list (FDW-6004). The
/// number is a message's own EventId, the const ResultCode of a hand-written message, or a named result code's number; for all three the
/// member is left unwritten with one blocker of its own, the reason names the number and where it came from, and nothing is written for
/// it, whatever its other returns carry. The named-code form is proved in ResultCodeNamedCodeTests.
/// </summary>
public sealed class ResultCodeFailureBelowBandsTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header;

    // Why declared here: the shared library's messages are numbered 21001, 22001 and 3; these two sit where the data node messages do.
    private const string LowSources = """
        public static class LowLog
        {
            [Fdw.MessageLogging.MessageLogging(EventId = 11124, Level = LogLevel.Error, Message = "PathNotFound")]
            public static IGenericMessage PathNotFound(ILogger logger) => null!;
        }

        public static class LowRefusal
        {
            public const int ResultCode = 11500;

            public static IGenericMessage Message(string text) => null!;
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
    public async Task AMessageNumberedBelow20000LeavesItsMemberUnwrittenWithTheNumberAndTheMessage()
    {
        var run = Only(await Members(LowSources + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(LowLog.PathNotFound(logger)));
            }
            """), "Service.Run");

        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, run.Blocker);
        var reason = Assert.Single(run.Detail);
        Assert.Contains("11124", reason, StringComparison.Ordinal);
        Assert.Contains("LowLog.PathNotFound", reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMessageNumberedBelow20000NeverEndsInAWrittenList()
    {
        var text = await Fixed(LowSources + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(LowLog.PathNotFound(logger)));

                public Result<int> Quiet(ILogger logger) => new Result<int>(Failure.From(OrderLog.Silent(logger)));
            }
            """);

        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes("));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodeRange("));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMessageNumberedThreeIsNamedWithItsNumberToo()
    {
        var run = Only(await Members(Header + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Silent(logger)));
            }
            """), "Service.Run");

        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, run.Blocker);
        Assert.Contains("numbered 3,", Assert.Single(run.Detail), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AHandWrittenMessageWhoseConstResultCodeIsBelow20000IsTheSame()
    {
        var run = Only(await Members(LowSources + """
            public class Service
            {
                public Result<int> Run() => new Result<int>(Failure.From(LowRefusal.Message("no")));
            }
            """), "Service.Run");

        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, run.Blocker);
        var reason = Assert.Single(run.Detail);
        Assert.Contains("11500", reason, StringComparison.Ordinal);
        Assert.Contains("LowRefusal.Message", reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task OneReturnBelow20000KeepsTheMemberUnwrittenWhateverItsOtherReturnsCarry()
    {
        var run = Only(await Members(LowSources + """
            public class Service
            {
                public Result<int> Run(bool found, ILogger logger) =>
                    found ? new Result<int>(Failure.From(OrderLog.Refused(logger))) : new Result<int>(Failure.From(LowLog.PathNotFound(logger)));
            }
            """), "Service.Run");

        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, run.Blocker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFollowerWhoseBodyReturnsBelow20000IsNotWrittenEither()
    {
        var members = await Members(LowSources + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(LowLog.PathNotFound(logger)));
            }
            """);

        var runner = Only(members, "Runner.Go");
        Assert.False(runner.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, runner.Blocker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfSuchAMemberWaitsBehindIt()
    {
        var members = await Members(LowSources + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(LowLog.PathNotFound(logger)));
            }

            public class Caller
            {
                public Result<int> Go(Service service, ILogger logger) => service.Run(logger);
            }
            """);

        var caller = Only(members, "Caller.Go");
        Assert.False(caller.Written);
        Assert.Equal(ResultCodeFixBlocker.CalleeDeclaresNothing, caller.Blocker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFailureNumberOf20000OrMoreIsWrittenAsBefore()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMessageThatStatesNoNumberAtAllKeepsItsOwnBlocker()
    {
        var run = Only(await Members(Header + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Plain(logger)));
            }
            """), "Service.Run");

        // Why CalleeDeclaresNothing: Plain makes a message with no number of its own, so it can declare its codes, and its caller waits on that
        // declaration as on any callee's (FDW-6005). What matters here is unchanged: it is not taken for a number below the bands.
        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.CalleeDeclaresNothing, run.Blocker);
    }

    private static ResultCodeFixMember Only(IReadOnlyList<ResultCodeFixMember> members, string name) =>
        members.Single(member => member.Name.Contains(name, StringComparison.Ordinal));

    private async Task<string> Fixed(string source)
    {
        var changed = await ResultCodeSolverTests.FixAll(await Build(source), TestContext.Current.CancellationToken);
        return await SolverFixture.TextOf(changed, "App");
    }

    private async Task<IReadOnlyList<ResultCodeFixMember>> Members(string source) =>
        await SolverFixture.Members(await Build(source.StartsWith("using", StringComparison.Ordinal) ? source : Header + source), ContractMemberPolicy.Write);

    private async Task<Solution> Build(string source)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", source.StartsWith("using", StringComparison.Ordinal) ? source : Header + source));
    }
}
