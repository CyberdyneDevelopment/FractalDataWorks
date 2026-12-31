using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The refresh of the result-code fix (FDW-6097): after a message is renumbered, the exact lists that name its old number are brought up to
/// date, and only where recomputing the member's list gives the old list with the moved numbers replaced.
/// </summary>
/// <remarks>
/// The library holds the messages as they are AFTER the renumbering: Moved carries 71000 (it was 41000), MovedToo carries 72000 (it was 42000),
/// Stayed still carries 41000, so 41000 is a number two messages shared of which only one moved, and Other carries 22001 and never moved.
/// </remarks>
public sealed class ResultCodeRefreshTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header;

    private const string Library = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;

        namespace Orders
        {
            public static class OrderLog
            {
                [MessageLogging(EventId = 71000, Level = LogLevel.Error, Message = "Moved")]
                public static IGenericMessage Moved(ILogger logger) => null;

                [MessageLogging(EventId = 72000, Level = LogLevel.Error, Message = "MovedToo")]
                public static IGenericMessage MovedToo(ILogger logger) => null;

                [MessageLogging(EventId = 41000, Level = LogLevel.Error, Message = "Stayed")]
                public static IGenericMessage Stayed(ILogger logger) => null;

                [MessageLogging(EventId = 22001, Level = LogLevel.Error, Message = "Other")]
                public static IGenericMessage Other(ILogger logger) => null;
            }
        }
        """;

    private static readonly (int Old, int New)[] Moves = [(41000, 71000), (42000, 72000)];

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
    public async Task AListThatNamesAMovedNumberIsRewrittenToTheNewNumber()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));

                [ReturnsResultCodes(22001)]
                public Result<int> Untouched(ILogger logger) => new Result<int>(Failure.From(OrderLog.Other(logger)));
            }
            """);

        var text = await TextOf(run);
        Assert.Contains("[ReturnsResultCodes(71000)]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[ReturnsResultCodes(41000)]", text, StringComparison.Ordinal);
        Assert.Contains("[ReturnsResultCodes(22001)]", text, StringComparison.Ordinal);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.Rewritten, member.Outcome);
        Assert.Contains("Service.Run", member.Name, StringComparison.Ordinal);
        Assert.Equal("41000", member.Written);
        Assert.Equal("71000", member.Recomputed);
        Assert.Equal("71000", member.Rewritten);
        Assert.Equal(41000, Assert.Single(member.MovedNumbers));
        Assert.Single(run.Changed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task OnlyTheMovedNumberOfAListChangesAndTheOthersKeepTheirPlace()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(22001, 41000)]
                public Result<int> Run(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.Other(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Contains("[ReturnsResultCodes(22001, 71000)]", await TextOf(run), StringComparison.Ordinal);
        Assert.Equal(ResultCodeRefreshOutcome.Rewritten, Assert.Single(run.Members).Outcome);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task OneNumberSharedByTwoMessagesOfWhichOnlyOneMovedKeepsTheOldNumberAndGainsTheNew()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Both(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.Stayed(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Contains("[ReturnsResultCodes(41000, 71000)]", await TextOf(run), StringComparison.Ordinal);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.Rewritten, member.Outcome);
        Assert.Equal("41000;71000", member.Recomputed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberThatOnlyReturnsTheMessageThatStayedIsLeftAsItIsAndNeedsNoPerson()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Stayed(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.Unchanged, member.Outcome);
        Assert.Equal(member.Written, member.Recomputed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMovedNumberInsideAHandRangeIsNotRewrittenAndNoMemberIsListedForIt()
    {
        var run = await Refresh("""
            public interface IRunner
            {
                [ReturnsResultCodeRange(40000, 49999)]
                [ReturnsResultCodeRange(70000, 79999)]
                Result<int> Go(ILogger logger);
            }

            public class Refusing : IRunner
            {
                [ReturnsResultCodeRange(40000, 49999)]
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        Assert.Empty(run.Members);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberWhoseRecomputedListDiffersForAnotherReasonIsLeftForAPerson()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.Other(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Contains("[ReturnsResultCodes(41000)]", await TextOf(run), StringComparison.Ordinal);
        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Equal("41000", member.Written);
        Assert.Equal("22001;71000", member.Recomputed);
        Assert.Contains("gains 22001", member.Reason, StringComparison.Ordinal);
        Assert.Null(member.Rewritten);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ANumberTheRecomputedListLacksIsLeftForAPersonAndNamed()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000, 43000)]
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Contains("lacks 43000", member.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ANewNumberOfARowWhoseOldNumberTheListDidNotHoldIsGainedForAnotherReasonAndLeftForAPerson()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.MovedToo(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Contains("gains 72000", member.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMovedNumberThatTheRecomputedListSimplyLostIsNotWrittenAsThoughNothingHadBeenThere()
    {
        // The recomputed list loses 41000, which is the old number of a row, and gains nothing: a rule that only looks at what was lost and gained
        // would write an empty list here. The member no longer returns the message at all, which is for a person.
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run() => Result<int>.Succeeded(1);
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Equal(string.Empty, member.Recomputed);
        Assert.Contains("neither 41000", member.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMovedNumberThatNeitherItNorItsNewNumberIsInTheRecomputedListIsLeftForAPerson()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Other(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Contains("neither 41000", member.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerReadsTheRefreshedListOfItsCalleeAndBothAreRewritten()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Inner(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));

                [ReturnsResultCodes(41000)]
                public Result<int> Outer(ILogger logger) => Inner(logger);
            }
            """);

        var text = await TextOf(run);
        Assert.Equal(2, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(71000)]"));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(41000)]"));
        Assert.All(run.Members, member => Assert.Equal(ResultCodeRefreshOutcome.Rewritten, member.Outcome));
        Assert.Equal(2, run.Members.Count);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerReadsTheRecomputedListOfACalleeLeftForAPersonAndIsLeftForAPersonToo()
    {
        var run = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Inner(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.Other(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));

                [ReturnsResultCodes(41000)]
                public Result<int> Outer(bool first, ILogger logger) => Inner(first, logger);
            }
            """);

        Assert.Empty(run.Changed);
        Assert.Equal(2, run.Members.Count);
        var outer = run.Members.Single(member => member.Name.Contains("Service.Outer", StringComparison.Ordinal));
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, outer.Outcome);
        Assert.Equal("22001;71000", outer.Recomputed);
        Assert.Contains("gains 22001", outer.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfAMemberThatCannotBeWorkedOutAgainCannotBeEitherAndTheReasonNamesTheCallee()
    {
        var run = await Refresh("""
            public class Service
            {
                private readonly System.Func<Result<int>> _given = () => Result<int>.Succeeded(1);

                [ReturnsResultCodes(41000)]
                public Result<int> Inner() => _given();

                [ReturnsResultCodes(41000)]
                public Result<int> Outer() => Inner();
            }
            """);

        Assert.Empty(run.Changed);
        Assert.Equal(2, run.Members.Count);
        var outer = run.Members.Single(member => member.Name.Contains("Service.Outer", StringComparison.Ordinal));
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, outer.Outcome);
        Assert.Null(outer.Recomputed);
        Assert.Contains("Service.Inner", outer.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AListThatWouldFallOutsideTheListOfTheMemberAboveItIsLeftForAPerson()
    {
        var run = await Refresh("""
            public interface IRunner
            {
                [ReturnsResultCodeRange(40000, 49999)]
                Result<int> Go(ILogger logger);
            }

            public class Refusing : IRunner
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Contains("outside", member.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AListOnATypeThatNamesAMovedNumberIsListedForAPersonAndNotRewritten()
    {
        var run = await Refresh("""
            [ReturnsResultCodes(41000)]
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Contains("type", member.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnArgumentThatIsNotANumberIsLeftForAPersonAndTheLineIsNotTouched()
    {
        var run = await Refresh("""
            public class Service
            {
                private const int Elsewhere = 22001;

                [ReturnsResultCodes(41000, Elsewhere)]
                public Result<int> Run(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.Other(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        Assert.Empty(run.Changed);
        var member = Assert.Single(run.Members);
        Assert.Equal(ResultCodeRefreshOutcome.LeftForAPerson, member.Outcome);
        Assert.Contains("not a number", member.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFileOutsideTheIncludeFoldersIsNotLookedAt()
    {
        var solution = await Build("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);

        var run = await ResultCodeRefreshRun.ApplyAsync(solution, new ResultCodeMoves(Moves), _ => false, TestContext.Current.CancellationToken);

        Assert.Empty(run.Changed);
        Assert.Empty(run.Members);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFixedPointASecondPassOverTheRefreshedSolutionChangesNothing()
    {
        var first = await Refresh("""
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Both(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.Stayed(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));

                [ReturnsResultCodes(42000)]
                public Result<int> Plain(ILogger logger) => new Result<int>(Failure.From(OrderLog.MovedToo(logger)));
            }
            """);
        Assert.Equal(2, first.Changed.Count + first.Members.Count - 1);

        var second = await ResultCodeRefreshRun.ApplyAsync(first.Solution, new ResultCodeMoves(Moves), _ => true, TestContext.Current.CancellationToken);

        Assert.Empty(second.Changed);
        Assert.All(second.Members, member => Assert.Equal(ResultCodeRefreshOutcome.Unchanged, member.Outcome));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public void ARowThatMovesANumberToItselfOrToNothingIsRefused()
    {
        Assert.Throws<ArgumentException>(() => new ResultCodeMoves([(41000, 41000)]));
        Assert.Throws<ArgumentException>(() => new ResultCodeMoves([(41000, 0)]));
        Assert.Throws<ArgumentException>(() => new ResultCodeMoves([(41000, 71000), (41000, 71000)]));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public void TwoMessagesThatShareAnOldNumberAndBothMovedAreTwoRowsOfOneNumber()
    {
        var moves = new ResultCodeMoves([(41000, 71000), (41000, 81000)]);

        Assert.True(moves.IsMoved(41000));
        Assert.Equal("71000,81000", string.Join(",", moves.NewNumbersOf(41000)));
        Assert.False(moves.IsMoved(71000));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TheDeclarationOfTheNamedParametersStaysWhereItIsWhenTheListIsRewritten()
    {
        var run = await Refresh("""
            public static class Runner
            {
                [ReturnsResultCodes(41000)]
                [ReturnsCodesOfArgument(nameof(run))]
                public static Result<int> Run(System.Func<Result<int>> run, ILogger logger)
                {
                    var made = run();
                    return made.IsSuccess ? new Result<int>(Failure.From(OrderLog.Moved(logger))) : made;
                }
            }
            """);

        var text = await TextOf(run);
        Assert.Contains("[ReturnsResultCodes(71000)]", text, StringComparison.Ordinal);
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsCodesOfArgument(nameof(run))]"));
        Assert.Equal(ResultCodeRefreshOutcome.Rewritten, Assert.Single(run.Members).Outcome);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerHandingALambdaReadsTheRefreshedListOfTheMemberItCalls()
    {
        var run = await Refresh("""
            public static class Runner
            {
                [ReturnsResultCodes(41000)]
                [ReturnsCodesOfArgument(nameof(run))]
                public static Result<int> Run(System.Func<Result<int>> run, ILogger logger)
                {
                    var made = run();
                    return made.IsSuccess ? new Result<int>(Failure.From(OrderLog.Moved(logger))) : made;
                }
            }

            public class Caller
            {
                [ReturnsResultCodes(22001, 41000)]
                public Result<int> Go(ILogger logger) =>
                    Runner.Run(() => new Result<int>(Failure.From(OrderLog.Other(logger))), logger);
            }
            """);

        var text = await TextOf(run);
        Assert.Contains("[ReturnsResultCodes(71000)]", text, StringComparison.Ordinal);
        Assert.Contains("[ReturnsResultCodes(22001, 71000)]", text, StringComparison.Ordinal);
        Assert.All(run.Members, member => Assert.Equal(ResultCodeRefreshOutcome.Rewritten, member.Outcome));
    }

    private async Task<Solution> Build(string app)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(workspace, ("Library", "Library", Library), ("App", "App", Header + app));
    }

    private async Task<ResultCodeRefreshRunResult> Refresh(string app) =>
        await ResultCodeRefreshRun.ApplyAsync(await Build(app), new ResultCodeMoves(Moves), _ => true, TestContext.Current.CancellationToken);

    private static Task<string> TextOf(ResultCodeRefreshRunResult run) => SolverFixture.TextOf(run.Solution, "App");
}
