using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A class member that an outside package can override and that implements interface members with declared lists takes their bands
/// (FDW-5806, the release session's ruling): FDW065 already bounds it by each of them, so stating the bands states the bound and leaves
/// the member as open to an outside subclass as the interface is. The relation is the one DeclaredResultCodes.Bounds finds, never a name.
/// </summary>
public sealed class ResultCodeInterfaceFollowerTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header;
    private const string LowBands = "[ReturnsResultCodeRange(20000, 39999)]";
    private const string NinthBand = "[ReturnsResultCodeRange(90000, 99999)]";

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
    public async Task AnAbstractClassMemberThatImplementsADeclaredInterfaceMemberTakesItsBands()
    {
        var text = await Fixed(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 39999)]
                [ReturnsResultCodeRange(90000, 99999)]
                Result<int> Go(ILogger logger);
            }

            public abstract class RunnerBase : IRunner
            {
                public abstract Result<int> Go(ILogger logger);
            }
            """);

        Assert.Equal(2, ResultCodeSolverTests.Count(text, LowBands));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, NinthBand));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AVirtualClassMemberTakesTheInterfacesBandsNotTheBandsOfItsOwnBody()
    {
        var text = await Fixed(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 39999)]
                [ReturnsResultCodeRange(90000, 99999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Equal(2, ResultCodeSolverTests.Count(text, LowBands));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, NinthBand));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes("));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberThatImplementsSeveralInterfacesTakesTheBandsCommonToAll()
    {
        var text = await Fixed(Header + """
            public interface IFirst
            {
                [ReturnsResultCodeRange(20000, 59999)]
                Result<int> Go(ILogger logger);
            }

            public interface ISecond
            {
                [ReturnsResultCodeRange(40000, 99999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IFirst, ISecond
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodeRange(40000, 59999)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberWhoseInterfacesShareNoBandIsPrintedAndNamesThem()
    {
        var members = await Members(Header + """
            public interface IFirst
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Go(ILogger logger);
            }

            public interface ISecond
            {
                [ReturnsResultCodeRange(60000, 69999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IFirst, ISecond
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var follower = members.Single(member => member.Name.StartsWith("Runner.Go", StringComparison.Ordinal) || member.Name.Contains(".Runner.Go", StringComparison.Ordinal));
        Assert.False(follower.Written);
        Assert.Equal("NoCommonBands", follower.Blocker.ToString());
        Assert.Contains(follower.Detail, line => line.Contains("IFirst.Go", StringComparison.Ordinal) && line.Contains("ISecond.Go", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberWhoseInterfaceMemberHasNoListIsPrintedAndNamesIt()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var follower = members.Single(member => member.Name.Contains(".Runner.Go", StringComparison.Ordinal) || member.Name.StartsWith("Runner.Go", StringComparison.Ordinal));
        Assert.False(follower.Written);
        Assert.Equal("InterfaceHasNoList", follower.Blocker.ToString());
        Assert.Contains(follower.Detail, line => line.Contains("IRunner.Go", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFollowerHasItsOwnKindApartFromRootsAndOpenOverrides()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 39999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Sub : Runner
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }
            """);

        var follower = members.Single(member => (member.Name.Contains(".Runner.Go", StringComparison.Ordinal) || member.Name.StartsWith("Runner.Go", StringComparison.Ordinal)) && member.Kind != ResultCodeFixMemberKind.Interface);
        Assert.Equal(ResultCodeFixMemberKind.InterfaceFollower, follower.Kind);
        Assert.True(follower.Written);
        var open = members.Single(member => member.Name.Contains("Sub.Go", StringComparison.Ordinal) || member.Name.StartsWith("Sub.Go", StringComparison.Ordinal));
        Assert.Equal(ResultCodeFixMemberKind.OpenOverride, open.Kind);
        Assert.True(open.Written);
        Assert.Equal(follower.List, open.List);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AHandWrittenListOnTheClassMemberIsNeverOverwrittenAndAWiderOneIsFdw065()
    {
        var solution = await Build(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                [ReturnsResultCodeRange(20000, 69999)]
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var changed = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);

        Assert.Equal(1, ResultCodeSolverTests.Count(await SolverFixture.TextOf(changed, "App"), "[ReturnsResultCodeRange(20000, 69999)]"));
        var outside = Assert.Single(await SolverFixture.Outside(changed));
        Assert.Contains("30000-69999", outside.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnExplicitImplementationIsNeverARootAndStaysExact()
    {
        var text = await Fixed(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 39999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                Result<int> IRunner.Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, LowBands));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AHookAnExplicitImplementationForwardsToStaysARootAndIsCounted()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 39999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                Result<int> IRunner.Go(ILogger logger) => GoCore(logger);

                protected virtual Result<int> GoCore(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        var hook = members.Single(member => member.Name.Contains("GoCore", StringComparison.Ordinal));
        Assert.Equal(ResultCodeFixMemberKind.Overridable, hook.Kind);
        Assert.False(hook.Written);
        Assert.Single(hook.Forwarders);
        Assert.Contains("IRunner.Go", hook.Forwarders[0], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberWithTheSameNameThatImplementsNothingDoesNotFollow()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 39999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                public virtual Result<int> Go(ILogger logger, int times) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }
            """);

        var overload = members.Single(member => member.Name.Contains("int)", StringComparison.Ordinal) && member.Name.Contains("Runner.Go", StringComparison.Ordinal));
        Assert.NotEqual(ResultCodeFixMemberKind.InterfaceFollower, overload.Kind);
        Assert.False(overload.Written);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task EvidenceOutsideTheBandsATakenListDeclaresIsReportedWithTheMessageAndItsBand()
    {
        var members = await Members(Header + """
            public interface IRunner
            {
                [ReturnsResultCodeRange(20000, 39999)]
                [ReturnsResultCodeRange(90000, 99999)]
                Result<int> Go(ILogger logger);
            }

            public class Runner : IRunner
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        var follower = members.Single(member => member.Kind == ResultCodeFixMemberKind.InterfaceFollower);
        Assert.True(follower.Written);
        var line = Assert.Single(follower.EvidenceOutside);
        Assert.Contains("61001", line, StringComparison.Ordinal);
        Assert.Contains("BandLog.Sixth", line, StringComparison.Ordinal);
        Assert.Contains("band 6", line, StringComparison.Ordinal);
        Assert.Contains("20000-39999", line, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AReturnedCodeOutsideAMembersOwnDeclaredListIsFdw065()
    {
        var solution = await Build(Header + """
            public class Runner
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }
            """);

        var outside = await SolverFixture.Outside(solution);

        Assert.NotEmpty(outside);
    }

    private async Task<string> Fixed(string source)
    {
        var solution = await Build(source);
        var changed = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);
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
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", source));
    }
}
