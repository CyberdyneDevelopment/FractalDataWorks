using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The contract is the root (FDW-5806, the release session's ruling on overrides): an override that an outside package can override again
/// declares its root's bands, unchanged; an override nobody outside can override keeps its exact list; and a root's bands come from the
/// evidence of every FDW member in its chain, never from the lists written on them.
/// </summary>
public sealed class ResultCodeOverrideRuleTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header;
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
    public async Task AnOpenOverrideOfARootTakesTheRootsBandsAndNotItsOwnCodes()
    {
        var text = await Fixed(Header + """
            public class Base
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Missing : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }

            public class Sixth : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        Assert.Equal(3, ResultCodeSolverTests.Count(text, SecondBand));
        Assert.Equal(3, ResultCodeSolverTests.Count(text, SixthBand));
        Assert.Equal(3, ResultCodeSolverTests.Count(text, NinthBand));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes("));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AClosedOverrideKeepsItsExactListAndItsEvidenceStillCountsForTheRoot()
    {
        var text = await Fixed(Header + """
            public class Base
            {
                public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public sealed class Missing : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }

            public class Sixth : Base
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(22001)]"));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(61001)]"));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, SecondBand));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, SixthBand));
        Assert.Equal(2, ResultCodeSolverTests.Count(text, NinthBand));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOpenOverrideWhoseRootHasNoListIsPrintedAndNamesItsRoot()
    {
        var members = await Members(await Build(Header + """
            public abstract class Runner
            {
                public abstract Result<int> Go(ILogger logger);
            }

            public class Only : Runner
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """));

        var open = members.Single(member => member.Name.Contains("Only.Go", StringComparison.Ordinal));
        Assert.False(open.Written);
        Assert.Equal("RootHasNoList", open.Blocker.ToString());
        Assert.Contains(open.Detail, line => line.Contains("Runner.Go", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOpenOverrideOfARootDeclaredByHandInAnAssemblyTheSolveDoesNotHoldDeclaresTheSameBands()
    {
        var root = await Image("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;

            public class Root
            {
                [ReturnsResultCodeRange(20000, 29999)]
                public virtual Result<int> Go(ILogger logger) => Result<int>.Succeeded(1);
            }
            """);

        var text = await Fixed(Header + """
            public class Impl : Root
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """, root);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, SecondBand));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes("));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOpenOverrideOfARootOutsideTheSolveWithNoDeclaredListIsPrintedAndNeverGetsAnExactList()
    {
        var root = await Image("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;

            public class Root
            {
                public virtual Result<int> Go(ILogger logger) => Result<int>.Succeeded(1);
            }
            """);
        var solution = await Build(Header + """
            public class Impl : Root
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """, root);

        var members = await Members(solution);

        var open = members.Single(member => member.Name.Contains("Impl.Go", StringComparison.Ordinal));
        Assert.False(open.Written);
        Assert.Equal("RootHasNoList", open.Blocker.ToString());
        Assert.Contains(open.Detail, line => line.Contains("Root.Go", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AnOutsideStyleSubclassIsHeldToTheBandsOfTheOverrideItOverrides()
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("Fdw", "Fdw", Header + """
                public class Base
                {
                    [ReturnsResultCodeRange(60000, 69999)]
                    public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
                }
                """),
            ("Package", "Package", Header + """
                public class Inside : Base
                {
                    [ReturnsResultCodes(61001)]
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Sixth(logger)));
                }

                public class Beyond : Base
                {
                    [ReturnsResultCodes(71001)]
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(BandLog.Seventh(logger)));
                }
                """));

        var outside = await SolverFixture.Outside(solution);

        var found = Assert.Single(outside);
        Assert.Contains("71001", found.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private async Task<string> Fixed(string source, MetadataReference? image = null)
    {
        var solution = await Build(source, image);
        var changed = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);
        return await SolverFixture.TextOf(changed, "App");
    }

    // Library, the codes, and the App project; the image, when given, is an assembly the solve does not hold, referenced as metadata.
    private async Task<Solution> Build(string source, MetadataReference? image = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var library = SolverFixture.Add(workspace, "Library", "Library", ResultCodeSources.Library, framework, [], []);
        var codes = SolverFixture.Add(workspace, "Codes", "Codes", ResultCodeBandTests.Codes, framework, [library], []);
        SolverFixture.Add(workspace, "App", "App", source, framework, [library, codes], image is null ? [] : [image]);
        return workspace.CurrentSolution;
    }

    private static Task<IReadOnlyList<ResultCodeFixMember>> Members(Solution solution) => SolverFixture.Members(solution, ContractMemberPolicy.Write);

    // An assembly the solve does not hold: compiled apart and handed to the solution as an image.
    private static async Task<MetadataReference> Image(string source)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        var compilation = CSharpCompilation.Create(
            "RootAssembly",
            [CSharpSyntaxTree.ParseText(source, cancellationToken: cancellationToken)],
            [.. framework, .. FdwTestReferences.All],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream, cancellationToken: cancellationToken);
        Assert.True(emitted.Success, string.Join("; ", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.ToString())));
        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
