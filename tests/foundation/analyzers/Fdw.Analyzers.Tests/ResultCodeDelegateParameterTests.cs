using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A member that returns what a delegate or a result it was GIVEN carries is written with the parameters it names, and its caller is read
/// through the argument (FDW-5881). A delegate that is not one of its own parameters is left for the domain to declare by hand, and an
/// argument the reading cannot follow leaves the caller unwritten, with the reason. Driven the way dotnet format drives the fix.
/// </summary>
public sealed class ResultCodeDelegateParameterTests : IDisposable
{
    private const string Header = "using System;\nusing System.Threading.Tasks;\n" + ResultCodeSolverTests.Header;

    // Why declared here: the shared library's messages are numbered 21001, 22001 and 3; this one sits where the data node messages do.
    private const string LowSources = """
        public static class LowLog
        {
            [Fdw.MessageLogging.MessageLogging(EventId = 11124, Level = LogLevel.Error, Message = "PathNotFound")]
            public static IGenericMessage PathNotFound(ILogger logger) => null!;
        }

        """;

    // Why one callee in several tests: it is the member whose declaration the callers are read through.
    private const string Runner = """
        public static class Runner
        {
            public static Result<int> Run(Func<Result<int>> run, ILogger logger)
            {
                var made = run();
                return made.IsSuccess ? new Result<int>(Failure.From(OrderLog.Refused(logger))) : made;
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
    public async Task AMemberReturningADelegateParametersResultIsWrittenWithItsOwnListAndTheNameOfTheParameter()
    {
        var text = await Fixed(Header + Runner);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(run))]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TwoDelegateParametersAreBothNamed()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public Result<int> Run(Func<Result<int>> first, Func<Result<int>> second) =>
                    first().IsSuccess ? second() : first();
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(first), nameof(second))]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AResultParameterAndADelegateParameterAreNamedTogetherInParameterOrder()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public Result<int> Run(Result<int> received, Func<Result<int>> run) =>
                    received.IsSuccess ? run() : received;
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(received), nameof(run))]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ADelegateThatReturnsABooleanIsNotNamed()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public Result<int> Run(Func<bool> keep, Func<Result<int>> run, ILogger logger) =>
                    keep() ? run() : new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(run))]"));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "nameof(keep)"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ADelegateThatReturnsATaskOfAResultIsNamed()
    {
        var text = await Fixed(Header + """
            public class Service
            {
                public async Task<Result<int>> Run(Func<Task<Result<int>>> run) => await run();
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(run))]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ADelegateHeldInAFieldIsNotWrittenAndTheReasonSaysToDeclareItByHand()
    {
        var members = await Members(Header + """
            public class Service
            {
                private readonly Func<Result<int>> _run;

                public Service(Func<Result<int>> run)
                {
                    _run = run;
                }

                public Result<int> Run() => _run();
            }
            """);

        var run = Only(members, "Service.Run");
        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.DelegateIsNotAParameter, run.Blocker);
        var reason = Assert.Single(run.Detail, line => !line.StartsWith("identity:", StringComparison.Ordinal));
        Assert.Contains("declare by hand", reason, StringComparison.Ordinal);
        Assert.Contains("'_run'", reason, StringComparison.Ordinal);
        Assert.Contains(run.Sites, site => site.Contains("a field", StringComparison.Ordinal) && site.Contains("'_run'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ADelegateHeldInAPropertyIsTheSame()
    {
        var members = await Members(Header + """
            public class Service
            {
                public Func<Result<int>> Handler { get; set; } = () => Result<int>.Succeeded(1);

                public Result<int> Run() => Handler();
            }
            """);

        var run = Only(members, "Service.Run");
        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.DelegateIsNotAParameter, run.Blocker);
        Assert.Contains(run.Sites, site => site.Contains("a property", StringComparison.Ordinal) && site.Contains("'Handler'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ADelegateHeldInALocalIsTheSameAndItsSiteNamesIt()
    {
        var members = await Members(Header + """
            public class Service
            {
                public Result<int> Run(ILogger logger)
                {
                    Func<Result<int>> step = () => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    return step();
                }
            }
            """);

        var run = Only(members, "Service.Run");
        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.DelegateIsNotAParameter, run.Blocker);
        Assert.Contains(run.Sites, site => site.Contains("'step'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerHandingALambdaIsWrittenWithTheMembersListAndTheLambdasCodes()
    {
        var text = await Fixed(Header + Runner + """
            public class Caller
            {
                public Result<int> Go(ILogger logger) =>
                    Runner.Run(() => new Result<int>(Failure.From(OrderLog.Missing(logger))), logger);
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001, 22001)]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerHandingAMethodGroupIsWrittenWithTheListThatMethodDeclares()
    {
        var text = await Fixed(Header + Runner + """
            public class Caller
            {
                private readonly ILogger _logger;

                public Caller(ILogger logger)
                {
                    _logger = logger;
                }

                private Result<int> Inner() => new Result<int>(Failure.From(OrderLog.Missing(_logger)));

                public Result<int> Go() => Runner.Run(Inner, _logger);
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(22001)]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001, 22001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerHandingALambdaWhoseReturnCannotBeFollowedWaitsAndIsNotReadFromTheMembersListAlone()
    {
        var members = await Members(Header + Runner + """
            public class Caller
            {
                private readonly Result<int> _last = Result<int>.Succeeded(0);

                public Result<int> Go(ILogger logger) => Runner.Run(() => _last, logger);
            }
            """);

        var go = Only(members, "Caller.Go");
        Assert.False(go.Written);
        Assert.Equal(ResultCodeFixBlocker.ArgumentCannotBeFollowed, go.Blocker);
        Assert.Contains(go.Detail, line => line.Contains("lambda", StringComparison.Ordinal) && line.Contains("cannot be followed", StringComparison.Ordinal));
        Assert.True(Only(members, "Runner.Run").Written);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerHandingADelegateVariableWaitsAndTheReasonNamesTheParameter()
    {
        var members = await Members(Header + Runner + """
            public class Caller
            {
                public Result<int> Go(ILogger logger)
                {
                    Func<Result<int>> step = () => new Result<int>(Failure.From(OrderLog.Missing(logger)));
                    return Runner.Run(step, logger);
                }
            }
            """);

        var go = Only(members, "Caller.Go");
        Assert.False(go.Written);
        Assert.Equal(ResultCodeFixBlocker.ArgumentCannotBeFollowed, go.Blocker);
        Assert.Contains(go.Detail, line => line.Contains("not a lambda or a method group (parameter 'run')", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerHandingADelegateHeldInAFieldWaits()
    {
        var members = await Members(Header + Runner + """
            public class Caller
            {
                private readonly Func<Result<int>> _run;

                public Caller(Func<Result<int>> run)
                {
                    _run = run;
                }

                public Result<int> Go(ILogger logger) => Runner.Run(_run, logger);
            }
            """);

        var go = Only(members, "Caller.Go");
        Assert.False(go.Written);
        Assert.Equal(ResultCodeFixBlocker.ArgumentCannotBeFollowed, go.Blocker);
        Assert.Contains(go.Detail, line => line.Contains("not a lambda or a method group (parameter 'run')", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerHandingItsOwnParameterOnWaitsAndTheSiteSaysItIsAParameter()
    {
        var members = await Members(Header + Runner + """
            public class Caller
            {
                public Result<int> Go(Func<Result<int>> run, ILogger logger) => Runner.Run(run, logger);
            }
            """);

        var go = Only(members, "Caller.Go");
        Assert.False(go.Written);
        Assert.Equal(ResultCodeFixBlocker.ArgumentCannotBeFollowed, go.Blocker);
        Assert.Contains(go.Sites, site => site.Contains("a parameter", StringComparison.Ordinal) && site.Contains("'run'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ALambdaReturningAFailureBelow20000LeavesTheCallerWithThatBlocker()
    {
        var members = await Members(Header + LowSources + Runner + """
            public class Caller
            {
                public Result<int> Go(ILogger logger) => Runner.Run(() => new Result<int>(Failure.From(LowLog.PathNotFound(logger))), logger);
            }
            """);

        var go = Only(members, "Caller.Go");
        Assert.False(go.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, go.Blocker);
        Assert.Contains(go.Detail, line => line.Contains("11124", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOpenOverrideTakesItsRootsDeclarationAndItsList()
    {
        var text = await Fixed(Header + """
            public abstract class Base
            {
                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(run))]
                public abstract Result<int> Run(Func<Result<int>> run);
            }

            public class Derived : Base
            {
                public override Result<int> Run(Func<Result<int>> run) => run();
            }
            """);

        Assert.Equal(2, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(run))]"));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOverrideIsNotGivenADeclarationItsRootDoesNotMake()
    {
        var members = await Members(Header + """
            public abstract class Base
            {
                [ReturnsResultCodes(21001)]
                public abstract Result<int> Run(Func<Result<int>> run);
            }

            public sealed class Derived : Base
            {
                public override Result<int> Run(Func<Result<int>> run) => run();
            }
            """);

        var derived = Only(members, "Derived.Run");
        Assert.False(derived.Written);
        Assert.Equal(ResultCodeFixBlocker.ReturnCannotBeFollowed, derived.Blocker);
        Assert.Contains(derived.Detail, line => line.Contains("root", StringComparison.Ordinal) && line.Contains("'run'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ASecondPassChangesNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var solution = await Build(Header + Runner + """
            public class Caller
            {
                public Result<int> Go(ILogger logger) =>
                    Runner.Run(() => new Result<int>(Failure.From(OrderLog.Missing(logger))), logger);
            }
            """);

        var first = await ResultCodeSolverTests.FixAll(solution, cancellationToken);
        var second = await ResultCodeSolverTests.FixAll(first, cancellationToken);

        Assert.Equal(await SolverFixture.TextOf(first, "App"), await SolverFixture.TextOf(second, "App"));
    }

    private static ResultCodeFixMember Only(IReadOnlyList<ResultCodeFixMember> members, string name) =>
        members.Single(member => member.Name.Contains(name, StringComparison.Ordinal));

    private async Task<string> Fixed(string source) =>
        await SolverFixture.TextOf(await ResultCodeSolverTests.FixAll(await Build(source), TestContext.Current.CancellationToken), "App");

    private async Task<IReadOnlyList<ResultCodeFixMember>> Members(string source) =>
        await SolverFixture.Members(await Build(source), ContractMemberPolicy.Write);

    private async Task<Solution> Build(string source)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", source));
    }
}
