using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW066 names the assembly of a callee that declares no list (FDW-5671): the text says it, for a build log, and the diagnostic's
/// <c>BlockerAssemblies</c> property carries the names, for a run of the fix over more than one project, which reads the names and
/// not the text to know which projects it must include.
/// </summary>
/// <remarks>
/// Why two compilations made by hand: the callee has to be in another assembly than the method, and the property is not part of what the
/// analyzer test framework compares.
/// </remarks>
public class UndeclaredResultCodesBlockerAssemblyTests
{
    private const string LibraryAssembly = "OrdersLibrary";

    private const string CallerAssembly = "OrdersCaller";

    private const string Header = """
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ACalleeInAnotherAssemblyIsNamedByItsAssemblyInTheTextAndInTheProperty()
    {
        var reported = await Reported(Header + """
            public class AssemblyBlockers1
            {
                public Result<int> Run(IOrderService orders) => orders.Undeclared();
            }
            """);

        var diagnostic = Assert.Single(reported);
        Assert.Contains("calls IOrderService.Undeclared, which declares no result codes (assembly " + LibraryAssembly + ")", diagnostic.GetMessage(), System.StringComparison.Ordinal);
        Assert.Equal(LibraryAssembly, diagnostic.Properties["BlockerAssemblies"]);
        Assert.Contains("(assembly " + LibraryAssembly + ")", diagnostic.Properties["Blocker"] ?? string.Empty, System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ACalleeInTheSameAssemblyIsNamedByThatAssembly()
    {
        var reported = await Reported(Header + """
            public class AssemblyBlockers2
            {
                public Result<int> Inner() => Result<int>.Succeeded(1);

                public Result<int> Run() => Inner();
            }
            """);

        var run = Assert.Single(reported, diagnostic => diagnostic.GetMessage().Contains("'Run'", System.StringComparison.Ordinal));
        Assert.Equal(CallerAssembly, run.Properties["BlockerAssemblies"]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMethodStoppedByAShapeAndNotByACalleeHasNoAssemblies()
    {
        var reported = await Reported(Header + """
            public class AssemblyBlockers3
            {
                public Result Run() => new Result();
            }
            """);

        var run = Assert.Single(reported, diagnostic => diagnostic.GetMessage().Contains("'Run'", System.StringComparison.Ordinal));
        Assert.True(run.Properties.ContainsKey("Blocker"));
        Assert.False(run.Properties.ContainsKey("BlockerAssemblies"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task EveryCalleeAssemblyIsGivenOnceAndSorted()
    {
        var reported = await Reported(Header + """
            public class AssemblyBlockers4
            {
                public Result<int> Inner() => Result<int>.Succeeded(1);

                public Result<int> Run(IOrderService orders, bool first)
                {
                    if (first)
                    {
                        return Inner();
                    }

                    return orders.Undeclared();
                }
            }
            """);

        var run = Assert.Single(reported, diagnostic => diagnostic.GetMessage().Contains("'Run'", System.StringComparison.Ordinal));
        Assert.Equal(CallerAssembly + ";" + LibraryAssembly, run.Properties["BlockerAssemblies"]);
    }

    // Why the specific option: the rule ships disabled, and the option of the compilation switches it on as an .editorconfig line would.
    private static async Task<IReadOnlyList<Diagnostic>> Reported(string callerSource)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        MetadataReference[] references = [.. framework, .. FdwTestReferences.All];

        var library = CSharpCompilation.Create(
            LibraryAssembly,
            [CSharpSyntaxTree.ParseText(ResultCodeSources.Library, cancellationToken: cancellationToken)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var caller = CSharpCompilation.Create(
            CallerAssembly,
            [CSharpSyntaxTree.ParseText(callerSource, cancellationToken: cancellationToken)],
            [.. references, library.ToMetadataReference()],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithSpecificDiagnosticOptions([new KeyValuePair<string, ReportDiagnostic>(UndeclaredResultCodesAnalyzer.DiagnosticId, ReportDiagnostic.Error)]));

        var diagnostics = await caller
            .WithAnalyzers([new UndeclaredResultCodesAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(cancellationToken);

        return [.. diagnostics.Where(diagnostic => string.Equals(diagnostic.Id, UndeclaredResultCodesAnalyzer.DiagnosticId, System.StringComparison.Ordinal))];
    }
}
