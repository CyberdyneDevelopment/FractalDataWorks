using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The solve of the result-code fix is a fixed point (FDW-5794, whole-solution runs 2 to 5): a member is found by what it is and not by the
/// symbol object a compilation happens to hand out, and a member that can be overridden is a contract whether or not it has a body.
/// </summary>
public sealed class ResultCodeSolverFixedPointTests : IDisposable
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

    private async Task<Solution> Build(params (string Name, string AssemblyName, string Source)[] projects)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(workspace, projects);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerWhoseReferenceToTheCalleesProjectIsAnotherCompilationOfItIsSolvedInTheSamePass()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        using var workspace = new AdhocWorkspace();
        var library = SolverFixture.Add(workspace, "Library", "Library", ResultCodeSources.Library, framework, [], []);
        var lower = SolverFixture.Add(workspace, "Lower", "Lower", Header + """
            public static class Inner
            {
                public static Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """, framework, [library], []);

        // What the whole-solution run met, in a form a workspace accepts: the caller reaches the callee's project through ANOTHER build of
        // it (an image emitted from a clone Compilation), so the callee symbol it sees has the same name and assembly and is not the symbol
        // the solver stored the member under. A workspace refuses a compilation as a project's reference, so the image is emitted.
        var lowerCompilation = await workspace.CurrentSolution.GetProject(lower)!.GetCompilationAsync(cancellationToken);
        Assert.NotNull(lowerCompilation);
        using var image = new MemoryStream();
        var emitted = lowerCompilation.WithOptions(lowerCompilation.Options.WithOptimizationLevel(OptimizationLevel.Release)).Emit(image, cancellationToken: cancellationToken);
        Assert.True(emitted.Success, string.Join("; ", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.ToString())));
        MetadataReference another = MetadataReference.CreateFromImage(image.ToArray());
        SolverFixture.Add(workspace, "App", "App", Header + """
            public class Caller
            {
                public Result<int> Run(ILogger logger) => Inner.Go(logger);
            }
            """, framework, [library], [another]);

        var changed = await ResultCodeSolverTests.FixAll(workspace.CurrentSolution, cancellationToken);

        Assert.Equal(1, ResultCodeSolverTests.Count(await SolverFixture.TextOf(changed, "Lower"), "[ReturnsResultCodes(21001)]"));
        Assert.Equal(1, ResultCodeSolverTests.Count(await SolverFixture.TextOf(changed, "App"), "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AVirtualMemberWithABodyGetsItsBodyUnitedWithItsOverridesAndNoOverrideIsLeftOutsideIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var solution = await Build(
            ("Library", "Library", ResultCodeSources.Library),
            ("App", "App", Header + """
                public class Base
                {
                    public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                public class Missing : Base
                {
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
                }

                public class Refusing : Base
                {
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
                """));

        var changed = await ResultCodeSolverTests.FixAll(solution, cancellationToken);

        // The root declares the bands of its body and of both overrides; each override is open (public, in a non-sealed type), so it declares its
        // root's bands unchanged and never its own exact list (FDW-5806).
        var text = await SolverFixture.TextOf(changed, "App");
        Assert.Equal(3, ResultCodeSolverTests.Count(text, "[ReturnsResultCodeRange(20000, 29999)]"));
        Assert.Equal(3, ResultCodeSolverTests.Count(text, "[ReturnsResultCodeRange(90000, 99999)]"));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(22001)]"));
        Assert.Equal(0, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
        Assert.Empty(await SolverFixture.Outside(changed));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TwoProjectsThatGiveOneMemberOneKeyAreARefusalThatNamesIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var source = Header + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """;
        var solution = await Build(("Library", "Library", ResultCodeSources.Library), ("Net10", "Same", source), ("Net11", "Same", source));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => ResultCodeSolverTests.FixAll(solution, cancellationToken));

        Assert.Contains("FDW-5208", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("Service.Run", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TheSingleMethodFixRegistersNothingOnAnOverridableMemberWithABodyAndOneActionOnAPlainMethod()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var solution = await Build(
            ("Library", "Library", ResultCodeSources.Library),
            ("App", "App", Header + """
                public class Base
                {
                    public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                public class Plain
                {
                    public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
                """));
        var project = solution.Projects.Last();
        var compilation = await project.GetCompilationAsync(cancellationToken);
        Assert.NotNull(compilation);
        var found = await compilation.WithAnalyzers([new UndeclaredResultCodesAnalyzer()]).GetAnalyzerDiagnosticsAsync(cancellationToken);
        var provider = new ResultCodeFixProvider();

        var registered = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var diagnostic in found.Where(diagnostic => string.Equals(diagnostic.Id, UndeclaredResultCodesAnalyzer.DiagnosticId, StringComparison.Ordinal)))
        {
            var count = 0;
            var document = project.GetDocument(diagnostic.Location.SourceTree)!;
            await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (_, _) => count++, cancellationToken));
            registered[diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)] = count;
        }

        Assert.Equal(0, registered.Single(pair => pair.Key.Contains("'Go'", StringComparison.Ordinal)).Value);
        Assert.Equal(1, registered.Single(pair => pair.Key.Contains("'Run'", StringComparison.Ordinal)).Value);
    }
}
