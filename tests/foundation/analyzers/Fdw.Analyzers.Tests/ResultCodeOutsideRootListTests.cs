using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A list the fix writes on a member lies inside the list of every member above it (FDW-5993): the base member it overrides and each interface
/// member it implements, the relation FDW065 enforces (DeclaredResultCodes.Bounds). Run 13 wrote three lists that fell outside a hand list or a
/// follower's list and FDW065 went from 1 to 6. A member outside the list above it is left unwritten with its own blocker and the report names
/// it; a hand-declared override outside a written root is named on the root. Nothing is widened by the fix.
/// </summary>
public sealed class ResultCodeOutsideRootListTests : IDisposable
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
    public async Task AClosedOverrideWhoseListWouldFallOutsideTheHandListOfItsBaseMemberIsLeftUnwritten()
    {
        var members = await Members(Header + """
            public abstract class Base
            {
                [ReturnsResultCodeRange(30000, 39999)]
                public abstract Result<int> Go(ILogger logger);
            }

            public sealed class Impl : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var impl = Only(members, "Impl.Go");
        Assert.False(impl.Written);
        Assert.Equal(ResultCodeFixBlocker.EvidenceOutsideRootList, impl.Blocker);
        var detail = Assert.Single(impl.Detail);
        Assert.Contains("21001", detail, StringComparison.Ordinal);
        Assert.Contains("30000-39999", detail, StringComparison.Ordinal);
        Assert.Contains("Base.Go", detail, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AClosedOverrideUnderAFollowersFixedListIsLeftUnwrittenAndTheFollowerIsStillWritten()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(30000, 39999)]
                [ReturnsResultCodeRange(90000, 99999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }

            public sealed class Sub : Runner
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var runner = members.Single(member => member.Kind == ResultCodeFixMemberKind.InterfaceFollower);
        Assert.True(runner.Written);
        var sub = Only(members, "Sub.Go");
        Assert.False(sub.Written);
        Assert.Equal(ResultCodeFixBlocker.EvidenceOutsideRootList, sub.Blocker);
        Assert.Contains("30000-39999;90000-99999", Assert.Single(sub.Detail), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task APlainImplementationOfAHandInterfaceMemberThatReturnsOutsideItIsLeftUnwritten()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(30000, 39999)]
                Result<int> Go(ILogger logger);
            }

            public sealed class Runner : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var runner = Only(members, "Runner.Go");
        Assert.False(runner.Written);
        Assert.Equal(ResultCodeFixBlocker.EvidenceOutsideRootList, runner.Blocker);
        Assert.Contains("IRunner.Go", Assert.Single(runner.Detail), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AClosedOverrideInsideTheListOfItsBaseMemberIsStillWritten()
    {
        var members = await Members(Header + """
            public abstract class Base
            {
                [ReturnsResultCodeRange(20000, 29999)]
                public abstract Result<int> Go(ILogger logger);
            }

            public sealed class Impl : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var impl = Only(members, "Impl.Go");
        Assert.True(impl.Written);
        Assert.Equal("21001", impl.List);
        Assert.Equal(ResultCodeFixBlocker.None, impl.Blocker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOpenOverrideStillCopiesItsRootsList()
    {
        var members = await Members(Header + """
            public abstract class Base
            {
                [ReturnsResultCodeRange(20000, 29999)]
                public abstract Result<int> Go(ILogger logger);
            }

            public class Open : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var open = Only(members, "Open.Go");
        Assert.True(open.Written);
        Assert.Equal("20000-29999", open.List);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfAMemberLeftUnwrittenWaitsBehindIt()
    {
        var members = await Members(Header + """
            public abstract class Base
            {
                [ReturnsResultCodeRange(30000, 39999)]
                public abstract Result<int> Go(ILogger logger);
            }

            public sealed class Impl : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public static class Caller
            {
                public static Result<int> Run(Impl impl, ILogger logger) => impl.Go(logger);
            }
            """);

        var caller = Only(members, "Caller.Run");
        Assert.False(caller.Written);
        Assert.Equal(ResultCodeFixBlocker.CalleeDeclaresNothing, caller.Blocker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AHandDeclaredOverrideOutsideAWrittenRootIsNamedOnTheRootWithItsCodesAndBand()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Go(ILogger logger);
            }

            public abstract class RunnerBase : IRunner
            {
                public abstract Result<int> Go(ILogger logger);
            }

            public sealed class Hand : RunnerBase
            {
                [ReturnsResultCodes(41001)]
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var root = members.Single(member => member.Kind == ResultCodeFixMemberKind.InterfaceFollower);
        Assert.True(root.Written);
        var line = Assert.Single(root.EvidenceOutside);
        Assert.Contains("Hand.Go", line, StringComparison.Ordinal);
        Assert.Contains("41001", line, StringComparison.Ordinal);
        Assert.Contains("band 4", line, StringComparison.Ordinal);
        Assert.Contains("20000-29999", line, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnImplementationInsideTheRootsListIsNotNamedOnTheRoot()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Go(ILogger logger);
            }

            public abstract class RunnerBase : IRunner
            {
                public abstract Result<int> Go(ILogger logger);
            }

            public sealed class Hand : RunnerBase
            {
                [ReturnsResultCodes(21001)]
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Empty(members.Single(member => member.Kind == ResultCodeFixMemberKind.InterfaceFollower).EvidenceOutside);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TheEvidenceOfAnOverrideUnderAnImplementationReachesTheBandsOfTheInterface()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }

            public sealed class Sub : Runner
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var runner = Only(members, "IRunner.Go");
        Assert.True(runner.Written);
        Assert.Contains("20000-29999", runner.List, StringComparison.Ordinal);
        Assert.Contains("60000-69999", runner.List, StringComparison.Ordinal);
        Assert.True(Only(members, "Sub.Go").Written);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ASecondPassOverTheseShapesChangesNothingAndLeavesNoFdw065OfItsOwn()
    {
        var solution = await Build(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(60000, 69999)]
                [ReturnsResultCodeRange(90000, 99999)]
                Result<int> Go(ILogger logger);

                [ReturnsResultCodeRange(30000, 39999)]
                Result<int> Stop(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));

                public Result<int> Stop(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public sealed class Sub : Runner
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var first = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);
        var second = await ResultCodeSolverTests.FixAll(first, TestContext.Current.CancellationToken);

        Assert.Equal(await SolverFixture.TextOf(first, "App"), await SolverFixture.TextOf(second, "App"));
        Assert.Empty(await SolverFixture.Outside(first));
    }

    private static ResultCodeFixMember Only(IReadOnlyList<ResultCodeFixMember> members, string name) =>
        members.Single(member => member.Name.Contains(name, StringComparison.Ordinal));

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
