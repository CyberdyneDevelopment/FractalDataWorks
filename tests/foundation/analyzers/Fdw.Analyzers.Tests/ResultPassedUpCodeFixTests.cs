using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The code fixes of FDW012 to FDW015 (FDW-10065): what they write passes the received result up whole, a failure as a failure and a cancel as a
/// cancel, in the type the function returns, and it compiles. Where that cannot be written no fix is offered, so the source stays as it is.
/// </summary>
public class ResultPassedUpCodeFixTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ADroppedResultGetsAVariableAndACheckThatPassesItUp()
    {
        await FixUnchecked("""
            using Fdw.Results;

            public class Test
            {
                public Result Run()
                {
                    {|FDW012:Save();|}
                    return Result.Succeeded();
                }

                private static Result<int> Save() => Result<int>.Succeeded(1);
            }
            """, """
            using Fdw.Results;

            public class Test
            {
                public Result Run()
                {
                    var saveResult = Save();
                    if (saveResult.IsFailure || saveResult.IsCancelled)
                    {
                        return saveResult.WithoutValue();
                    }

                    return Result.Succeeded();
                }

                private static Result<int> Save() => Result<int>.Succeeded(1);
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AResultKeptButNeverReadIsCheckedAndPassedUpInTheReturnedType()
    {
        await FixUnchecked("""
            using Fdw.Results;

            public class Test
            {
                public Result<string> Run()
                {
                    {|FDW012:var saved = Save();|}
                    return Result<string>.Succeeded("done");
                }

                private static Result<int> Save() => Result<int>.Succeeded(1);
            }
            """, """
            using Fdw.Results;

            public class Test
            {
                public Result<string> Run()
                {
                    var saved = Save();
                    if (saved.IsFailure || saved.IsCancelled)
                    {
                        return saved.PassUp<string>();
                    }

                    return Result<string>.Succeeded("done");
                }

                private static Result<int> Save() => Result<int>.Succeeded(1);
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AResultDroppedWhereNoResultIsReturnedGetsNoFix()
    {
        const string Source = """
            using Fdw.Results;

            public class Test
            {
                public void Run()
                {
                    {|FDW012:Save();|}
                }

                private static Result Save() => Result.Succeeded();
            }
            """;

        await FixUnchecked(Source, Source);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ASuccessBranchWithNoOtherPathGetsOneThatPassesTheResultUp()
    {
        await FixUnhandled("""
            using Fdw.Results;

            public class Test
            {
                public Result<string> Run(Result<int> result)
                {
                    {|FDW013:if|} (result.IsSuccess)
                    {
                        System.Console.WriteLine("ok");
                    }

                    return Result<string>.Succeeded("done");
                }
            }
            """, """
            using Fdw.Results;

            public class Test
            {
                public Result<string> Run(Result<int> result)
                {
                    if (result.IsSuccess)
                    {
                        System.Console.WriteLine("ok");
                    }
                    else if (result.IsFailure || result.IsCancelled)
                    {
                        return result.PassUp<string>();
                    }

                    return Result<string>.Succeeded("done");
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AFailureMadeFromAResultsMessagesBecomesThatResultPassedUp()
    {
        await FixBrokenChain("""
            using Fdw.Results;

            public class Test
            {
                public Result<string> Typed(Result<int> made) => new Result<string>({|FDW015:Failure.From(made.Messages)|});

                public Result Plain(Result<int> made) => new Result({|FDW015:Failure.From(made.FailureReason())|});

                public Result Same(Result made) => new Result({|FDW015:Failure.From(made.Messages)|});
            }
            """, """
            using Fdw.Results;

            public class Test
            {
                public Result<string> Typed(Result<int> made) => made.PassUp<string>();

                public Result Plain(Result<int> made) => made.WithoutValue();

                public Result Same(Result made) => made;
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ACatchThatLogsAndReturnsASuccessPutsTheLoggedMessageInIt()
    {
        await FixException("""
            using System;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Result<int> Run(ILogger logger)
                {
                    try
                    {
                        return Result<int>.Succeeded(int.Parse("1"));
                    }
                    catch (InvalidOperationException)
                    {
                        OrderLog.Refused(logger);
                        {|FDW014:return Result<int>.Succeeded(0);|}
                    }
                }
            }
            """, """
            using System;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Result<int> Run(ILogger logger)
                {
                    try
                    {
                        return Result<int>.Succeeded(int.Parse("1"));
                    }
                    catch (InvalidOperationException)
                    {
                        var exceptionMessage = OrderLog.Refused(logger);
                        return Result<int>.Succeeded(0, exceptionMessage);
                    }
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ACatchThatLogsAndReturnsNothingReturnsTheLoggedMessageAsAFailure()
    {
        // Why CS0029 in the fixed source: Failure converts to a result by the unions' own conversion, which the compiler of this test does not know.
        await FixException("""
            using System;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Result Run(ILogger logger)
                {
                    try
                    {
                        return Result.Succeeded();
                    }
                    {|FDW014:catch|} (InvalidOperationException)
                    {
                        OrderLog.Refused(logger);
                    }

                    return Result.Succeeded();
                }
            }
            """, """
            using System;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Result Run(ILogger logger)
                {
                    try
                    {
                        return Result.Succeeded();
                    }
                    catch (InvalidOperationException)
                    {
                        return {|CS0029:Failure.From(OrderLog.Refused(logger))|};
                    }

                    return Result.Succeeded();
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AFailureMemberOfTheClassDoesNotHideTheFailureTheFixWrites()
    {
        // FDW-8802: the bare name is the method here, and the fix wrote code that did not compile (CS0119).
        await FixException("""
            using System;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Result Run(ILogger logger)
                {
                    try
                    {
                        return Result.Succeeded();
                    }
                    {|FDW014:catch|} (InvalidOperationException)
                    {
                        OrderLog.Refused(logger);
                    }

                    return Result.Succeeded();
                }

                private static Result Failure() => Result.Succeeded();
            }
            """, """
            using System;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Result Run(ILogger logger)
                {
                    try
                    {
                        return Result.Succeeded();
                    }
                    catch (InvalidOperationException)
                    {
                        return {|CS0029:global::Fdw.Results.Failure.From(OrderLog.Refused(logger))|};
                    }

                    return Result.Succeeded();
                }

                private static Result Failure() => Result.Succeeded();
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AFileThatDoesNotImportTheResultsGetsTheFullName()
    {
        // FDW-8802: with no using of Fdw.Results the bare name means nothing (CS0103).
        await FixException("""
            using System;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Fdw.Results.Result Run(ILogger logger)
                {
                    try
                    {
                        return Fdw.Results.Result.Succeeded();
                    }
                    {|FDW014:catch|} (InvalidOperationException)
                    {
                        OrderLog.Refused(logger);
                    }

                    return Fdw.Results.Result.Succeeded();
                }
            }
            """, """
            using System;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Fdw.Results.Result Run(ILogger logger)
                {
                    try
                    {
                        return Fdw.Results.Result.Succeeded();
                    }
                    catch (InvalidOperationException)
                    {
                        return {|CS0029:global::Fdw.Results.Failure.From(OrderLog.Refused(logger))|};
                    }

                    return Fdw.Results.Result.Succeeded();
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ACatchThatLogsNoMessageGetsNoFix()
    {
        const string Source = """
            using System;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Test
            {
                public Result Run(ILogger logger)
                {
                    try
                    {
                        return Result.Succeeded();
                    }
                    catch (InvalidOperationException)
                    {
                        Console.WriteLine("refused");
                        {|FDW014:return Result.Succeeded();|}
                    }
                }
            }
            """;

        await FixException(Source, Source);
    }

    // The configured line ending is the other one, as it is on a machine whose own differs from the file's: the fix takes the file's.
    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    [InlineData("\r\n", "lf")]
    [InlineData("\n", "crlf")]
    public async Task TheWrittenLinesTakeTheDocumentsLineEnding(string lineEnd, string configured)
    {
        const string Source = """
            using Fdw.Results;

            public class Test
            {
                public Result Run()
                {
                    {|FDW012:Save();|}
                    return Result.Succeeded();
                }

                private static Result<int> Save() => Result<int>.Succeeded(1);
            }
            """;
        const string Fixed = """
            using Fdw.Results;

            public class Test
            {
                public Result Run()
                {
                    var saveResult = Save();
                    if (saveResult.IsFailure || saveResult.IsCancelled)
                    {
                        return saveResult.WithoutValue();
                    }

                    return Result.Succeeded();
                }

                private static Result<int> Save() => Result<int>.Succeeded(1);
            }
            """;

        var test = CodeFixTest<UncheckedResultAnalyzer, UncheckedResultCodeFixProvider>(
            Lf(Source).Replace("\n", lineEnd, System.StringComparison.Ordinal),
            Lf(Fixed).Replace("\n", lineEnd, System.StringComparison.Ordinal));
        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n\n[*.cs]\nend_of_line = " + configured + "\n"));

        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    private static Task FixUnchecked(string source, string fixedSource) => Fix<UncheckedResultAnalyzer, UncheckedResultCodeFixProvider>(source, fixedSource);

    private static Task FixUnhandled(string source, string fixedSource) => Fix<UnhandledFailurePathAnalyzer, UnhandledFailurePathCodeFixProvider>(source, fixedSource);

    private static Task FixBrokenChain(string source, string fixedSource) => Fix<BrokenResultChainAnalyzer, BrokenResultChainCodeFixProvider>(source, fixedSource);

    private static Task FixException(string source, string fixedSource) => Fix<ExceptionNotPropagatedAnalyzer, ExceptionNotPropagatedCodeFixProvider>(source, fixedSource);

    // Why the markup is kept where source and fixed source are one: no fix is offered there, so the diagnostic remains and the test says so.
    private static Task Fix<TAnalyzer, TFix>(string source, string fixedSource)
        where TAnalyzer : DiagnosticAnalyzer, new()
        where TFix : CodeFixProvider, new() =>
        CodeFixTest<TAnalyzer, TFix>(Lf(source), Lf(fixedSource)).RunAsync(TestContext.Current.CancellationToken);

    private static CSharpCodeFixTest<TAnalyzer, TFix, DefaultVerifier> CodeFixTest<TAnalyzer, TFix>(string source, string fixedSource)
        where TAnalyzer : DiagnosticAnalyzer, new()
        where TFix : CodeFixProvider, new()
    {
        var test = new CSharpCodeFixTest<TAnalyzer, TFix, DefaultVerifier>
        {
            TestCode = source,
            FixedCode = fixedSource,
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        if (string.Equals(source, fixedSource, System.StringComparison.Ordinal))
        {
            test.FixedState.MarkupHandling = MarkupMode.Allow;
        }

        var library = test.TestState.AdditionalProjects["Library"];
        library.Sources.Add(("/Library/Library.cs", Lf(ResultCodeSources.Library)));
        library.ReferenceAssemblies = FdwTestReferences.Framework;
        library.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.TestState.AdditionalProjectReferences.Add("Library");

        return test;
    }

    private static string Lf(string source) => source.Replace("\r\n", "\n", System.StringComparison.Ordinal);
}
