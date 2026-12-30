using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A contract member declares whole failure bands (FDW-5806): band 9 and every band the lists of at least two FDW implementations reach,
/// written where the implementations agree and printed where they do not; a closed-world member keeps the exact union.
/// </summary>
public sealed class ResultCodeBandTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header;

    // A second failure band besides the library's (21001 and 22001 are band 2).
    internal const string Codes = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;

        namespace Orders
        {
            public static class BandLog
            {
                [MessageLogging(EventId = 61001, Level = LogLevel.Error, Message = "Sixth")]
                public static IGenericMessage Sixth(ILogger logger) => null!;

                [MessageLogging(EventId = 71001, Level = LogLevel.Error, Message = "Seventh")]
                public static IGenericMessage Seventh(ILogger logger) => null!;
            }
        }
        """;

    private const string SecondBand = "[ReturnsResultCodeRange(20000, 29999)]";
    private const string SixthBand = "[ReturnsResultCodeRange(60000, 69999)]";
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
    public async Task AContractWithTwoImplementationsInTwoBandsGetsOneRangePerBandAndBandNine()
    {
        var text = await Fixed(Header + """
            public interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            public class Refusing : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Sixth : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, SecondBand));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, SixthBand));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, NinthBand));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(61001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AContractWithOneImplementationIsNotWrittenAndNeitherIsItsCaller()
    {
        var text = await Fixed(Header + """
            public interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            public class Refusing : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Caller
            {
                public Result<int> Run(IRunner runner, ILogger logger) => runner.Go(logger);
            }
            """);

        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodeRange("));
        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnImplementationWithNoDerivedListKeepsTheContractFromBeingWritten()
    {
        var text = await Fixed(Header + """
            public interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            public class Refusing : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Given : IRunner
            {
                private readonly System.Func<Result<int>> _given = () => Result<int>.Succeeded(1);

                public Result<int> Go(ILogger logger) => _given();
            }
            """);

        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodeRange("));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AClosedWorldInterfaceKeepsTheExactUnionAndGetsNoBandNine()
    {
        var text = await Fixed(Header + """
            internal interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            internal class Refusing : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            internal class Sixth : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001, 61001)]"));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodeRange("));
        Assert.DoesNotContain("90000", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOverridableMemberWithABodyAndOneOverrideIsWrittenBecauseTheBodyCountsAsOneImplementation()
    {
        var text = await Fixed(Header + """
            public class Base
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Sixth : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        // The root and its one open override (public, in a non-sealed type) each declare the three bands.
        Assert.Equal(2, ResultCodeSolverTests.Count(text, SecondBand));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, SixthBand));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, NinthBand));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnImplementerThatDeclaresOnlyAtItsClassIsHeldToTheContractsBands()
    {
        var solution = await Build(Header + """
            [ReturnsResultCodeRange(20000, 29999)]
            public interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            [ReturnsResultCodes(61001)]
            public class Sixth : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        var outside = await SolverFixture.Outside(solution);

        Assert.Contains(outside, diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("'Go'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberAddedToATypeThatCarriesBandsTakesThemAndItsImplementerOutsideThemGetsFdw065()
    {
        var solution = await Build(Header + """
            [ReturnsResultCodeRange(20000, 29999)]
            public interface IRunner
            {
                Result<int> Go(ILogger logger);

                Result<int> Stop(ILogger logger);
            }

            public class Sixth : IRunner
            {
                [ReturnsResultCodeRange(20000, 29999)]
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                [ReturnsResultCodes(61001)]
                public Result<int> Stop(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        var outside = await SolverFixture.Outside(solution);

        Assert.Single(outside);
        Assert.Contains("'Stop'", outside[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnInterfaceWhoseMembersShareTheBandsGetsOneAttributeOnTheTypeAndNoneOnTheMembers()
    {
        var text = await Fixed(Header + """
            public interface IRunner
            {
                Result<int> Go(ILogger logger);

                Result<int> Stop(ILogger logger);
            }

            public class Refusing : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                public Result<int> Stop(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Sixth : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));

                public Result<int> Stop(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        var interfaceLine = text.IndexOf("public interface IRunner", StringComparison.Ordinal);
        var members = text.IndexOf("Result<int> Go(ILogger logger);", StringComparison.Ordinal);
        Assert.Equal(1, ResultCodeSolverTests.Count(text, SecondBand));
        Assert.True(text.IndexOf(SecondBand, StringComparison.Ordinal) < interfaceLine, "the bands are on the type, above it");
        Assert.True(interfaceLine < members);
        Assert.Equal(0, ResultCodeSolverTests.Count(text[interfaceLine..], SecondBand));
    }

    private async Task<string> Fixed(string source)
    {
        var solution = await Build(source);
        var changed = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);
        return await SolverFixture.TextOf(changed, "App");
    }

    private async Task<Solution> Build(string source)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(workspace, ("Library", "Library", ResultCodeSources.Library), ("Codes", "Codes", Codes), ("App", "App", source));
    }
}
