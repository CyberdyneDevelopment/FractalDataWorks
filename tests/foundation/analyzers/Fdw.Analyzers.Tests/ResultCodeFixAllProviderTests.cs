using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The result-code Fix All as the command-line tool calls it (FDW-5656): the 11 fix tests run the provider through the test framework,
/// which names the action's key and the document, and passed while `dotnet format` could not get an action from it.
/// </summary>
/// <remarks>
/// <para>
/// What `dotnet format analyzers` does, read from its source (dotnet/sdk, CodeFixApplier): it takes the first diagnostic of the id it is
/// fixing that has a syntax tree, asks the provider to register its fixes for that one diagnostic, keeps the first action registered (none
/// when that diagnostic carries nothing the fix can write), builds a Fix All context for the whole solution with that action's equivalence
/// key (null when there is none) and the one diagnostic id, and asks the Fix All provider for an action. Each test here does exactly that
/// with diagnostics made by hand, so the part under test is the provider and not the analyzers.
/// </para>
/// </remarks>
public class ResultCodeFixAllProviderTests
{
    private const string Carried = "Carried";
    private const string Missing = "Missing";

    private static readonly string[] ForeignIds = ["CS8019"];

    private const string Source = """
        using Fdw.Results;

        public class Orders
        {
            public int Other() => 0;

            public int Place() => 1;

            [ReturnsResultCodes(21001)]
            public int Cancel() => 2;
        }
        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ToolGetsAnActionWhenItsFirstDiagnosticIsNotFixable()
    {
        using var workspace = new AdhocWorkspace();
        var document = await ReadyDocument(workspace, Source);
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(root);

        var diagnostics = new List<Diagnostic>
        {
            Report("FDW066", Method(root, "Other").Identifier.GetLocation(), Properties()),
            Report("FDW066", Method(root, "Place").Identifier.GetLocation(), Properties((Carried, "23001"))),
        };

        var registered = await FirstRegistered(document, diagnostics);
        Assert.Null(registered);

        var changed = await RunLikeDotnetFormat(document, diagnostics, "FDW066");
        Assert.Contains("[ReturnsResultCodes(23001)]", changed, System.StringComparison.Ordinal);
        Assert.Contains("using Fdw.Results;", changed, System.StringComparison.Ordinal);
        Assert.Equal(1, Count(changed, "[ReturnsResultCodes(23001)]"));
        Assert.Equal(0, Count(changed, "Other() => 0;\n    ["));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ToolGetsTheSameActionWhenTheFirstDiagnosticIsFixable()
    {
        using var workspace = new AdhocWorkspace();
        var document = await ReadyDocument(workspace, Source);
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(root);

        var diagnostics = new List<Diagnostic>
        {
            Report("FDW066", Method(root, "Place").Identifier.GetLocation(), Properties((Carried, "23001"))),
        };

        var registered = await FirstRegistered(document, diagnostics);
        Assert.NotNull(registered);
        Assert.NotNull(registered.EquivalenceKey);

        var changed = await RunLikeDotnetFormat(document, diagnostics, "FDW066");
        Assert.Equal(1, Count(changed, "[ReturnsResultCodes(23001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ManyDiagnosticsOfOneMethodAreOneEditThroughTheToolsCall()
    {
        using var workspace = new AdhocWorkspace();
        var document = await ReadyDocument(workspace, Source);
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(root);

        var body = Method(root, "Cancel").ExpressionBody;
        Assert.NotNull(body);
        var site = body.Expression.GetLocation();
        var diagnostics = new List<Diagnostic>
        {
            Report("FDW065", site, Properties((Missing, "22001"))),
            Report("FDW065", site, Properties((Missing, "22001"))),
        };

        var changed = await RunLikeDotnetFormat(document, diagnostics, "FDW065");
        Assert.Equal(1, Count(changed, "[ReturnsResultCodes(21001, 22001)]"));
        Assert.DoesNotContain("22001, 22001", changed, System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AnIdThatIsNotThisProvidersGetsNoAction()
    {
        using var workspace = new AdhocWorkspace();
        var document = await ReadyDocument(workspace, Source);
        var provider = new ResultCodeFixProvider();
        var context = new FixAllContext(
            document,
            provider,
            FixAllScope.Solution,
            null,
            ForeignIds,
            new ToolDiagnostics([]),
            TestContext.Current.CancellationToken);

        var fixAll = provider.GetFixAllProvider();
        Assert.NotNull(fixAll);

        var action = await fixAll.GetFixAsync(context);
        Assert.Null(action);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AProjectThatDoesNotCompileIsNotReadAndTheProjectIsNamed()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Broken", LanguageNames.CSharp);
        var document = project.AddDocument("Orders.cs", Source);

        var refused = await RefusalOf(document);

        Assert.Contains("wrote nothing", refused, System.StringComparison.Ordinal);
        Assert.Contains("project Broken does not compile", refused, System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AGeneratorThatThrowsIsNotReadAndTheProjectAndGeneratorAreNamed()
    {
        using var workspace = new AdhocWorkspace();
        var document = await ReadyDocument(workspace, Source);
        var project = document.Project.AddAnalyzerReference(new ThrowingGeneratorReference());
        document = project.GetDocument(document.Id)!;

        var refused = await RefusalOf(document);

        Assert.Contains("project Library: the generator ThrowingGenerator threw InvalidOperationException: the generator failed", refused, System.StringComparison.Ordinal);
        Assert.DoesNotContain("does not compile", refused, System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AGeneratorThatOnlyReportsInfoDoesNotStopTheRun()
    {
        using var workspace = new AdhocWorkspace();
        var document = await ReadyDocument(workspace, Source);
        var project = document.Project.AddAnalyzerReference(new InfoGeneratorReference());
        document = project.GetDocument(document.Id)!;
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(root);

        var diagnostics = new List<Diagnostic>
        {
            Report("FDW066", Method(root, "Place").Identifier.GetLocation(), Properties((Carried, "23001"))),
        };

        var changed = await RunLikeDotnetFormat(document, diagnostics, "FDW066");
        Assert.Equal(1, Count(changed, "[ReturnsResultCodes(23001)]"));
    }

    // The sequence of dotnet format's CodeFixApplier up to the action; the run is asked to read the document's solution.
    private static async Task<string> RefusalOf(Document document)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var provider = new ResultCodeFixProvider();
        var context = new FixAllContext(document, provider, FixAllScope.Solution, null, new[] { "FDW066" }, new ToolDiagnostics([]), cancellationToken);

        var fixAll = provider.GetFixAllProvider();
        Assert.NotNull(fixAll);
        var action = await fixAll.GetFixAsync(context);
        Assert.NotNull(action);

        var thrown = await Assert.ThrowsAsync<System.InvalidOperationException>(() => action.GetOperationsAsync(cancellationToken));
        return thrown.Message;
    }

    // Why references: the fix refuses to read a project that does not compile (FDW-5671), so the project these tests give it has the
    // framework and the Fdw assemblies the source uses.
    private static async Task<Document> ReadyDocument(AdhocWorkspace workspace, string text)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        var project = workspace
            .AddProject("Library", LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .WithMetadataReferences([.. framework, .. FdwTestReferences.All]);
        return project.AddDocument("Orders.cs", text);
    }

    private static async Task<CodeAction?> FirstRegistered(Document document, List<Diagnostic> diagnostics)
    {
        var provider = new ResultCodeFixProvider();
        CodeAction? registered = null;
        var first = diagnostics.First(diagnostic => diagnostic.Location.SourceTree is not null);
        await provider.RegisterCodeFixesAsync(new CodeFixContext(
            document,
            first,
            (action, _) => registered ??= action,
            TestContext.Current.CancellationToken));
        return registered;
    }

    // The sequence of dotnet format's CodeFixApplier, ending with the text of the document the action changes.
    private static async Task<string> RunLikeDotnetFormat(Document document, List<Diagnostic> diagnostics, string id)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var provider = new ResultCodeFixProvider();
        var registered = await FirstRegistered(document, diagnostics);

        var context = new FixAllContext(
            document,
            provider,
            FixAllScope.Solution,
            registered?.EquivalenceKey,
            new[] { id },
            new ToolDiagnostics(diagnostics),
            cancellationToken);

        var fixAll = provider.GetFixAllProvider();
        Assert.NotNull(fixAll);
        Assert.Contains(FixAllScope.Solution, fixAll.GetSupportedFixAllScopes());

        var action = await fixAll.GetFixAsync(context);
        Assert.NotNull(action);

        var operations = await action.GetOperationsAsync(cancellationToken);
        var apply = operations.OfType<ApplyChangesOperation>().Single();
        var changed = apply.ChangedSolution.GetDocument(document.Id);
        Assert.NotNull(changed);
        return (await changed.GetTextAsync(cancellationToken)).ToString();
    }

    private static MethodDeclarationSyntax Method(SyntaxNode root, string name) =>
        root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => string.Equals(method.Identifier.ValueText, name, System.StringComparison.Ordinal));

    private static ImmutableDictionary<string, string?> Properties(params (string Name, string Value)[] pairs) =>
        pairs.ToImmutableDictionary(pair => pair.Name, pair => (string?)pair.Value);

    private static Diagnostic Report(string id, Location location, ImmutableDictionary<string, string?> properties) =>
        Diagnostic.Create(
            new DiagnosticDescriptor(id, "title", "message", "Usage", DiagnosticSeverity.Info, isEnabledByDefault: true),
            location,
            additionalLocations: null,
            properties,
            messageArgs: []);

    private static int Count(string text, string part)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(part, index, System.StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += part.Length;
        }

        return count;
    }

    // What dotnet format's own provider does: the diagnostics of its analysis, whatever the project or document asked for.
    private sealed class ToolDiagnostics(List<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
    {
        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);
    }

    // A generator the project carries, as the analyzer references of a workspace load do.
    private sealed class ThrowingGeneratorReference : GeneratorReference<ThrowingGenerator>
    {
    }

    private sealed class InfoGeneratorReference : GeneratorReference<InfoGenerator>
    {
    }

    private abstract class GeneratorReference<TGenerator> : AnalyzerReference
        where TGenerator : IIncrementalGenerator, new()
    {
        public override string? FullPath => null;

        public override object Id => typeof(TGenerator).FullName ?? typeof(TGenerator).Name;

        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];

        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];

        // Why one instance: the workspace keeps its own record of a project's generators by instance, so a reference that makes new ones on
        // every call is not found again.
        private readonly ImmutableArray<ISourceGenerator> _generators = [new TGenerator().AsSourceGenerator()];

        public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => _generators;

        public override ImmutableArray<ISourceGenerator> GetGeneratorsForAllLanguages() => GetGenerators(LanguageNames.CSharp);
    }

    private sealed class ThrowingGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (_, _) => throw new System.InvalidOperationException("the generator failed"));
    }

    private sealed class InfoGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (output, _) => output.ReportDiagnostic(Inform("TST001")));

        // Why a parameter for the id: a descriptor with an id written in its own declaration asks for analyzer release tracking (RS2008).
        private static Diagnostic Inform(string id) =>
            Diagnostic.Create(new DiagnosticDescriptor(id, "title", "an option's Id cannot be read", "Test", DiagnosticSeverity.Info, isEnabledByDefault: true), Location.None);
    }
}
