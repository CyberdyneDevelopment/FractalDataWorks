using System.Collections.Generic;
using System.Linq;
using System.Threading;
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
/// The solver of the result-code fix (FDW-5766), driven the way dotnet format drives the fix: the Fix All of the solution scope, over
/// the diagnostics the real FDW066 analyzer reports on projects that compile.
/// </summary>
public class ResultCodeSolverTests
{
    internal const string Header = """
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfAMethodWithNoListYetGetsTheCodesOfItsCallee()
    {
        var text = await Fixed(("App", Header + """
            public class Service
            {
                public Result<int> Inner(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                public Result<int> Run(ILogger logger) => Inner(logger);
            }
            """));

        Assert.Equal(2, Count(text["App"], "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACycleOfTwoMethodsSettlesOnTheUnionOfTheirFailures()
    {
        var text = await Fixed(("App", Header + """
            public class Service
            {
                public Result<int> First(bool again, ILogger logger) =>
                    again ? Second(false, logger) : new Result<int>(Failure.From(OrderLog.Refused(logger)));

                public Result<int> Second(bool again, ILogger logger) =>
                    again ? First(false, logger) : new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }
            """));

        Assert.Equal(2, Count(text["App"], "[ReturnsResultCodes(21001, 22001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnInterfaceMemberGetsTheUnionOfItsImplementationsAndEachKeepsItsOwn()
    {
        var text = await Fixed(("App", Header + """
            public interface IRunner
            {
                Result<int> Go(ILogger logger);
            }

            public class Refusing : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Missing : IRunner
            {
                public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }
            """));

        // An interface an outside implementer can implement declares bands (FDW-5806): the band of both lists, and band 9; each keeps its own.
        Assert.Equal(1, Count(text["App"], "[ReturnsResultCodeRange(20000, 29999)]"));
        Assert.Equal(1, Count(text["App"], "[ReturnsResultCodeRange(90000, 99999)]"));
        Assert.Equal(1, Count(text["App"], "[ReturnsResultCodes(21001)]"));
        Assert.Equal(1, Count(text["App"], "[ReturnsResultCodes(22001)]"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AnAbstractMemberGetsTheBandsOfItsOverrides()
    {
        var text = await Fixed(("App", Header + """
            public abstract class Runner
            {
                public abstract Result<int> Go(ILogger logger);
            }

            public class Refusing : Runner
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }

            public class Missing : Runner
            {
                public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }
            """));

        // The abstract root and its two open overrides (public, in non-sealed types) each declare the bands of both overrides, and band 9.
        Assert.Equal(3, Count(text["App"], "[ReturnsResultCodeRange(20000, 29999)]"));
        Assert.Equal(3, Count(text["App"], "[ReturnsResultCodeRange(90000, 99999)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberReachedFromAnotherProjectIsSolvedFromItsImplementationsThere()
    {
        var text = await Fixed(
            ("Contracts", Header + """
                public interface IRunner
                {
                    Result<int> Go(ILogger logger);
                }
                """),
            ("App", Header + """
                public class Refusing : IRunner
                {
                    public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                public class Missing : IRunner
                {
                    public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
                }

                public class Caller
                {
                    public Result<int> Run(IRunner runner, ILogger logger) => runner.Go(logger);
                }
                """));

        // The contract in the other project gets its bands from the two implementations here, and the caller is solved in the same pass.
        Assert.Equal(1, Count(text["Contracts"], "[ReturnsResultCodeRange(20000, 29999)]"));
        Assert.Equal(1, Count(text["Contracts"], "[ReturnsResultCodeRange(90000, 99999)]"));
        Assert.Equal(1, Count(text["App"], "[ReturnsResultCodes(21001)]"));
        Assert.Equal(1, Count(text["App"], "[ReturnsResultCodes(22001)]"));
        Assert.Equal(1, Count(text["App"], "[ReturnsResultCodeRange(20000, 29999)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMethodThatCallsOneItCannotDeriveIsLeftUnwrittenAsIsTheOneItCalls()
    {
        var text = await Fixed(("App", Header + """
            public class Service
            {
                private readonly IGenericMessage _stored = null!;

                public Result<int> Given(ILogger logger) => new Result<int>(Failure.From(_stored));

                public Result<int> Run(ILogger logger) => Given(logger);
            }
            """));

        Assert.DoesNotContain("ReturnsResultCodes", text["App"], System.StringComparison.Ordinal);
    }

    // What the solver proposes is a fixed point: applying a pass and solving again proposes nothing more (FDW-5794, whole-solution runs 2 to 4
    // found five files a second pass would still change). The fixtures are the shapes the tests above prove one by one.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task SolvingAgainAfterApplyingProposesNothingMore()
    {
        var fixtures = new (string Name, (string Name, string Source)[] Projects)[]
        {
            ("a chain", [("App", Header + """
                public class Service
                {
                    public Result<int> Inner(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    public Result<int> Run(ILogger logger) => Inner(logger);
                }
                """)]),
            ("a cycle", [("App", Header + """
                public class Service
                {
                    public Result<int> First(bool again, ILogger logger) =>
                        again ? Second(false, logger) : new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    public Result<int> Second(bool again, ILogger logger) =>
                        again ? First(false, logger) : new Result<int>(Failure.From(OrderLog.Missing(logger)));
                }
                """)]),
            ("an interface and its callers", [("App", Header + """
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
                """)]),
            ("an extension method called reduced, static and as a block member", [("App", Header + """
                public interface IGateway
                {
                    [ReturnsResultCodeRange(20000, 29999)]
                    Result<int> Run(ILogger logger);
                }

                public static class GatewayExtensions
                {
                    public static Result<int> Repeat(this IGateway gateway, ILogger logger, int times) => gateway.Run(logger);

                    public static Result<int> Fetch<T>(this IGateway gateway, ILogger logger) => gateway.Run(logger);
                }

                public class Caller
                {
                    public Result<int> Reduced(IGateway gateway, ILogger logger) => gateway.Repeat(logger, 2);

                    public Result<int> Static(IGateway gateway, ILogger logger) => GatewayExtensions.Repeat(gateway, logger, 2);

                    public Result<int> Generic(IGateway gateway, ILogger logger) => gateway.Fetch<string>(logger);
                }
                """)]),
            ("a class member that follows its interfaces", [("App", Header + """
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

                public class Sub : Runner
                {
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
                }

                public class Caller
                {
                    public Result<int> Run(Runner runner, ILogger logger) => runner.Go(logger);
                }
                """)]),
            ("a callee in another project", [
                ("Lower", Header + """
                    public static class Inner
                    {
                        public static Result<int> Fill(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    }
                    """),
                ("App", Header + """
                    public class Caller
                    {
                        public Result<int> Fill(ILogger logger)
                        {
                            var result = Inner.Fill(logger);
                            return result.IsFailure ? result.PassUp<int>() : Result<int>.Succeeded(1);
                        }
                    }
                    """)]),
            ("a virtual member with overrides", [("App", Header + """
                public class Base
                {
                    public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                public class Missing : Base
                {
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
                }

                public class Caller
                {
                    public Result<int> Run(Base target, ILogger logger) => target.Go(logger);
                }
                """)]),
            ("a virtual root with an open and a sealed override", [("App", Header + """
                public class Base
                {
                    public virtual Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                public sealed class Missing : Base
                {
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
                }

                public class Open : Base
                {
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
                """)]),
            ("an abstract root with one open override", [("App", Header + """
                public abstract class Runner
                {
                    public abstract Result<int> Go(ILogger logger);
                }

                public class Only : Runner
                {
                    public override Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
                """)]),
            ("a method that can only succeed", [("App", Header + """
                public class Service
                {
                    public Result<int> Ok() => Result<int>.Succeeded(1);

                    public Result<int> Run() => Ok();
                }
                """)]),
        };

        foreach (var (name, projects) in fixtures)
        {
            var passes = await Passes(2, projects);

            Assert.True(passes[0].Count == passes[1].Count && passes[0].All(pair => string.Equals(passes[1][pair.Key], pair.Value, System.StringComparison.Ordinal)), "a second pass changed the fixture '" + name + "'");
        }
    }

    // The projects are given in dependency order, each referencing every one before it, after the library of the other analyzer tests.
    private static async Task<Dictionary<string, string>> Fixed(params (string Name, string Source)[] projects) => (await Passes(1, projects))[0];

    // The text of every project after each of the given number of passes; each pass analyzes the solution the one before it made and applies Fix All.
    private static async Task<List<Dictionary<string, string>>> Passes(int count, (string Name, string Source)[] projects)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        using var workspace = new AdhocWorkspace();
        var earlier = new List<ProjectId>();
        foreach (var (name, source) in new[] { ("Library", ResultCodeSources.Library) }.Concat(projects))
        {
            var id = ProjectId.CreateNewId(name);
            workspace.AddProject(ProjectInfo.Create(
                id,
                VersionStamp.Create(),
                name,
                name,
                LanguageNames.CSharp,
                compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                    .WithSpecificDiagnosticOptions([new KeyValuePair<string, ReportDiagnostic>(UndeclaredResultCodesAnalyzer.DiagnosticId, ReportDiagnostic.Error)]),
                metadataReferences: [.. framework, .. FdwTestReferences.All],
                projectReferences: earlier.Select(project => new ProjectReference(project)).ToList()));
            workspace.AddDocument(id, name + ".cs", SourceText.From(source));
            earlier.Add(id);
        }

        var solution = workspace.CurrentSolution;
        var passes = new List<Dictionary<string, string>>();
        for (var pass = 0; pass < count; pass++)
        {
            solution = await FixAll(solution, cancellationToken);
            var text = new Dictionary<string, string>();
            foreach (var project in solution.Projects)
            {
                text[project.Name] = (await project.Documents.Single().GetTextAsync(cancellationToken)).ToString();
            }

            passes.Add(text);
        }

        return passes;
    }

    internal static async Task<Solution> FixAll(Solution solution, CancellationToken cancellationToken)
    {
        var reported = new Dictionary<ProjectId, List<Diagnostic>>();
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(cancellationToken);
            Assert.NotNull(compilation);
            var found = await compilation
                .WithAnalyzers([new UndeclaredResultCodesAnalyzer()])
                .GetAnalyzerDiagnosticsAsync(cancellationToken);
            reported[project.Id] = [.. found.Where(diagnostic => string.Equals(diagnostic.Id, UndeclaredResultCodesAnalyzer.DiagnosticId, System.StringComparison.Ordinal))];
        }

        var provider = new ResultCodeFixProvider();
        var context = new FixAllContext(
            solution.Projects.Last().Documents.First(),
            provider,
            FixAllScope.Solution,
            null,
            new[] { UndeclaredResultCodesAnalyzer.DiagnosticId },
            new ByProject(reported),
            cancellationToken);

        var fixAll = provider.GetFixAllProvider();
        Assert.NotNull(fixAll);
        var action = await fixAll.GetFixAsync(context);
        Assert.NotNull(action);
        var operations = await action.GetOperationsAsync(cancellationToken);
        return operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
    }

    internal static int Count(string text, string part)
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

    // What dotnet format's own provider does for a project: the diagnostics of its analysis that sit in that project.
    internal sealed class ByProject(Dictionary<ProjectId, List<Diagnostic>> reported) : FixAllContext.DiagnosticProvider
    {
        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(reported[project.Id]);

        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(reported[document.Project.Id]);

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(reported[project.Id]);
    }
}
