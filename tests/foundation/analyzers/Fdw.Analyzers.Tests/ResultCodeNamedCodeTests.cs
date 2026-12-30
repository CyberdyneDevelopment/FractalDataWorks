using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A failure built from a named result code carries the code's number (Failure.From puts one message in the result with the code's Id as its
/// result code), so the reader follows it (FDW-5811): by the collection the call is made on and the option's name, looked up in the assembly
/// attribute DeclaredTypeOptionId that the assembly declaring the option publishes (FDW-5893), in source, in a project reference and in a
/// metadata reference.
/// </summary>
public sealed class ResultCodeNamedCodeTests : IDisposable
{
    private const string Header = ResultCodeSolverTests.Header + "using Fdw.Collections.Attributes;\nusing Fdw.Results.Abstractions;\n";

    // Why apart from Header: the declaring assembly of the metadata test is compiled alone, and Header uses the Orders namespace of the Library project.
    private const string DeclaredHeader = "using Fdw.Collections.Attributes;\nusing Fdw.Results.Abstractions;\n";

    private const string DeclaredAttributes = """
        [assembly: DeclaredTypeOptionId(typeof(OrderResultCodes), "Refused", Id = "21001")]
        [assembly: DeclaredTypeOptionId(typeof(OrderResultCodes), "Missing", Id = "22001")]
        [assembly: DeclaredTypeOptionId(typeof(OrderResultCodes), "Done", Id = "11000")]
        [assembly: DeclaredTypeOptionId(typeof(OrderResultCodes), "Unpublished")]

        """;

    private const string DeclaredTypes = """
        public abstract class CodeCollection
        {
            public static IResultCode ByName(string name) => null!;
        }

        public abstract class OrderResultCodes : CodeCollection
        {
            public static IResultCode Missing => null!;

            public static IResultCode NotFound => null!;
        }

        public static class OrderResultCodes_RefusedExtension
        {
            extension(OrderResultCodes)
            {
                public static IResultCode Refused() => null!;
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
    public async Task AFailureOfANamedCodeByLiteralNameCarriesTheCodesNumber()
    {
        var text = await Fixed(Run("new Result<int>(Failure.From(OrderResultCodes.ByName(\"Refused\")))"));

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TheGeneratedAccessorOfANamedCodeIsReadTheSameWay()
    {
        var text = await Fixed(Run("new Result<int>(Failure.From(OrderResultCodes.Refused()))"));

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TheGeneratedPropertyOfANamedCodeIsReadTheSameWay()
    {
        var text = await Fixed(Run("new Result<int>(Failure.From(OrderResultCodes.Missing))"));

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(22001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task APropertyOfTheCollectionThatIsNoOptionIsANamedReason()
    {
        var member = await Unwritten(Run("new Result<int>(Failure.From(OrderResultCodes.NotFound))"));

        Assert.Contains("there is no option 'NotFound' in collection OrderResultCodes", string.Join(" ", member.Detail), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFailureThatAlsoTakesALoggerAndDetailsIsReadByItsFirstArgument()
    {
        var text = await Fixed("""
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderResultCodes.ByName("Missing"), logger));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(22001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACodeHeldInALocalAssignedOnceIsFollowed()
    {
        var text = await Fixed("""
            public class Service
            {
                public Result<int> Run(ILogger logger)
                {
                    var code = OrderResultCodes.ByName("Missing");
                    return new Result<int>(Failure.From(code));
                }
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(22001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ChainReadsTheOuterCodeUnitedWithWhatTheInnerResultCanCarry()
    {
        var text = await Fixed("""
            public class Service
            {
                [ReturnsResultCodes(22001)]
                public Result Inner(ILogger logger) => new Result(Failure.From(OrderLog.Missing(logger)));

                public Result Run(ILogger logger) => Inner(logger).Chain(OrderResultCodes.ByName("Refused"));
            }
            """);

        Assert.Equal(1, ResultCodeSolverTests.Count(text, "[ReturnsResultCodes(21001, 22001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AFailureOfASuccessBandCodeLeavesItsMemberUnwrittenWithTheNumberAndTheCode()
    {
        var members = await Members(Run("new Result<int>(Failure.From(OrderResultCodes.ByName(\"Done\")))"));

        var run = members.Single(member => member.Name.Contains("Service.Run", StringComparison.Ordinal));
        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, run.Blocker);
        var reason = Assert.Single(run.Detail);
        Assert.Contains("'Done'", reason, StringComparison.Ordinal);
        Assert.Contains("11000", reason, StringComparison.Ordinal);
        Assert.Contains("OrderResultCodes", reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AMemberWithASuccessBandCodeAmongItsReturnsIsNotWrittenFromTheOthers()
    {
        var members = await Members(Run("System.DateTime.UtcNow.Ticks > 0 ? new Result<int>(Failure.From(OrderResultCodes.ByName(\"Done\"))) : new Result<int>(Failure.From(OrderResultCodes.ByName(\"Refused\")))"));

        var run = members.Single(member => member.Name.Contains("Service.Run", StringComparison.Ordinal));
        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, run.Blocker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AChainWhoseOuterCodeIsBelow20000IsTheSame()
    {
        var members = await Members("""
            public class Service
            {
                [ReturnsResultCodes(22001)]
                public Result Inner(ILogger logger) => new Result(Failure.From(OrderLog.Missing(logger)));

                public Result Run(ILogger logger) => Inner(logger).Chain(OrderResultCodes.ByName("Done"));
            }
            """);

        var run = members.Single(member => member.Name.Contains("Service.Run", StringComparison.Ordinal));
        Assert.False(run.Written);
        Assert.Equal(ResultCodeFixBlocker.FailureNumberBelowFailureBands, run.Blocker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ANameThatIsNotALiteralIsANamedReason()
    {
        var run = await Unwritten("""
            public class Service
            {
                public Result<int> Run(string name) => new Result<int>(Failure.From(OrderResultCodes.ByName(name.Trim())));
            }
            """);

        Assert.Contains(run.Detail, line => line.Contains("not a literal", StringComparison.Ordinal) && line.Contains("OrderResultCodes", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACodeHeldInAFieldIsANamedReason()
    {
        var run = await Unwritten("""
            public class Service
            {
                private readonly IResultCode _code = null!;

                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(_code));
            }
            """);

        Assert.Contains(run.Detail, line => line.Contains("'_code'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACodeHeldInALocalAssignedTwiceIsANamedReason()
    {
        var run = await Unwritten("""
            public class Service
            {
                public Result<int> Run(bool first)
                {
                    var code = OrderResultCodes.ByName("Refused");
                    if (first)
                    {
                        code = OrderResultCodes.ByName("Missing");
                    }

                    return new Result<int>(Failure.From(code));
                }
            }
            """);

        Assert.Contains(run.Detail, line => line.Contains("assigned 2 times", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ANameThatNamesNothingIsADefectAtTheSite()
    {
        var run = await Unwritten(Run("new Result<int>(Failure.From(OrderResultCodes.ByName(\"Typo\")))"));

        Assert.Contains(run.Detail, line => line.Contains("no option 'Typo'", StringComparison.Ordinal) && line.Contains("OrderResultCodes", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnOptionWhoseNumberIsNotPublishedIsSaidToExistWithoutOne()
    {
        var run = await Unwritten(Run("new Result<int>(Failure.From(OrderResultCodes.ByName(\"Unpublished\")))"));

        Assert.Contains(run.Detail, line => line.Contains("'Unpublished'", StringComparison.Ordinal) && line.Contains("not published", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnAssemblyThatPublishesNoOptionNumbersAtAllIsItsOwnReason()
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("Declared", "Declared", Header + DeclaredTypes),
            ("App", "App", Header + Run("new Result<int>(Failure.From(OrderResultCodes.ByName(\"Refused\")))")));

        var run = (await SolverFixture.Members(solution, ContractMemberPolicy.Write)).Single(member => member.Name.Contains("Service.Run", StringComparison.Ordinal));

        Assert.False(run.Written);
        Assert.Contains(run.Detail, line => line.Contains("publishes no", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TheAttributeIsReadWhereTheOptionIsDeclaredInTheSameCompilation()
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", Header + DeclaredAttributes + DeclaredTypes + Run("new Result<int>(Failure.From(OrderResultCodes.ByName(\"Refused\")))")));

        var changed = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);

        Assert.Equal(1, ResultCodeSolverTests.Count(await SolverFixture.TextOf(changed, "App"), "[ReturnsResultCodes(21001)]"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task TheAttributeIsReadThroughAMetadataReference()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var framework = await FdwTestReferences.Framework.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        var compilation = CSharpCompilation.Create(
            "DeclaredImage",
            [CSharpSyntaxTree.ParseText(DeclaredHeader + DeclaredAttributes + DeclaredTypes, cancellationToken: cancellationToken)],
            [.. framework, .. FdwTestReferences.All],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream, cancellationToken: cancellationToken);
        Assert.True(emitted.Success, string.Join("; ", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.ToString())));
        var image = MetadataReference.CreateFromImage(stream.ToArray());
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var library = SolverFixture.Add(workspace, "Library", "Library", ResultCodeSources.Library, framework, [], []);
        var codes = SolverFixture.Add(workspace, "Codes", "Codes", ResultCodeBandTests.Codes, framework, [library], []);
        SolverFixture.Add(workspace, "App", "App", Header + Run("new Result<int>(Failure.From(OrderResultCodes.ByName(\"Refused\")))"), framework, [library, codes], [image]);

        var changed = await ResultCodeSolverTests.FixAll(workspace.CurrentSolution, cancellationToken);

        Assert.Equal(1, ResultCodeSolverTests.Count(await SolverFixture.TextOf(changed, "App"), "[ReturnsResultCodes(21001)]"));
    }

    private static string Run(string failure) => $$"""
        public class Service
        {
            public Result<int> Run(ILogger logger) => {{failure}};
        }
        """;

    // Library, the codes, the attribute, a project that declares the option (and the attribute entries), and the App project that calls it.
    private async Task<Solution> Build(string app)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        return await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("Declared", "Declared", Header + DeclaredAttributes + DeclaredTypes),
            ("App", "App", Header + app));
    }

    private async Task<string> Fixed(string app)
    {
        var changed = await ResultCodeSolverTests.FixAll(await Build(app), TestContext.Current.CancellationToken);
        return await SolverFixture.TextOf(changed, "App");
    }

    private async Task<IReadOnlyList<ResultCodeFixMember>> Members(string app) => await SolverFixture.Members(await Build(app), ContractMemberPolicy.Write);

    private async Task<ResultCodeFixMember> Unwritten(string app)
    {
        var run = (await Members(app)).Single(member => member.Name.Contains("Service.Run", StringComparison.Ordinal));
        Assert.False(run.Written);
        return run;
    }
}
