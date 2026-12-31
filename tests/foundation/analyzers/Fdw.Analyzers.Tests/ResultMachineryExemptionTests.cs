using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW066 and FDW065 do not report the methods the analyzer already understands by their symbol (FDW-5670): the factories of the unions
/// that make a result of what they are given, and the members that hand on the result they are called on. The methods live in
/// Fdw.Abstractions, so the test declares a minimal copy of its own, with the real names, and compiles against nothing else; any other method
/// of the same types is still reported.
/// </summary>
public class ResultMachineryExemptionTests
{
    // Both Renewed methods build an empty result with new, which the analyzer does not follow, so the message says why the fix cannot write a list.
    private const string NewObject = " (the fix cannot write it: it returns a new object)";

    // The first two arguments of FDW066's text for a method that returns a result (FDW-6005 gave the text two arguments: a method that makes a
    // message is told something else).
    private const string ResultReturning = "returns a result";

    private const string TypeDefault = ", or to its type as the default for its members";

    private const string Source = """
        namespace Fdw.Results
        {
            public sealed class ReturnsResultCodesAttribute : System.Attribute
            {
                public ReturnsResultCodesAttribute(params int[] codes)
                {
                }
            }

            public sealed class ReturnsResultCodeRangeAttribute : System.Attribute
            {
                public ReturnsResultCodeRangeAttribute(int first, int last)
                {
                }
            }

            public readonly struct Result
            {
                public static Result Succeeded() => new Result();

                public Result Caused(string why) => new Result();

                public Result WithDetails(string details) => new Result();

                public Result Chain(string code) => new Result();

                public Result {|#0:Renewed|}() => new Result();
            }

            public readonly struct Result<T>
            {
                public static Result<T> Succeeded(T value) => new Result<T>();

                public static Result<T> NoValue() => new Result<T>();

                public Result<T> Caused(string why) => new Result<T>();

                public Result WithoutValue() => new Result();

                public Result<T> EmptyWhenNone() => new Result<T>();

                public Result<T> Chain(string code) => new Result<T>();

                public Result<T> {|#1:Renewed|}() => new Result<T>();
            }

            public sealed class Failure
            {
                public static Failure From(string message) => new Failure();

                public Result ToResult() => new Result();
            }

            public sealed class Cancelled
            {
                public static Cancelled From(string message) => new Cancelled();

                public Result ToResult() => new Result();
            }
        }
        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task TheFactoriesAndTheMembersThatHandTheResultOnAreNotReportedButAnyOtherMethodIs()
    {
        var test = new CSharpAnalyzerTest<UndeclaredResultCodesAnalyzer, DefaultVerifier>
        {
            TestCode = Source,
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n\n[*.cs]\ndotnet_diagnostic.FDW066.severity = error\n"));
        test.ExpectedDiagnostics.Add(new DiagnosticResult(UndeclaredResultCodesAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("Renewed", ResultReturning, TypeDefault, NewObject));
        test.ExpectedDiagnostics.Add(new DiagnosticResult(UndeclaredResultCodesAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("Renewed", ResultReturning, TypeDefault, NewObject));

        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task TheFactoryOfAMessageIsNotReportedButAnyOtherMethodThatMakesOneIs()
    {
        var test = new CSharpAnalyzerTest<UndeclaredResultCodesAnalyzer, DefaultVerifier>
        {
            TestCode = Source + """


                namespace Fdw.Messages
                {
                    public interface IGenericMessage
                    {
                    }

                    public sealed class GenericMessage : IGenericMessage
                    {
                        public static GenericMessage Create(string message, int? resultCode) => new GenericMessage();

                        public static GenericMessage {|FDW066:Other|}(string message) => Create(message, null);
                    }

                    public static class Elsewhere
                    {
                        public static IGenericMessage {|FDW066:Create|}(string message) => GenericMessage.Create(message, null);
                    }
                }
                """,
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n\n[*.cs]\ndotnet_diagnostic.FDW066.severity = error\n"));
        test.ExpectedDiagnostics.Add(new DiagnosticResult(UndeclaredResultCodesAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("Renewed", ResultReturning, TypeDefault, NewObject));
        test.ExpectedDiagnostics.Add(new DiagnosticResult(UndeclaredResultCodesAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("Renewed", ResultReturning, TypeDefault, NewObject));

        await test.RunAsync(TestContext.Current.CancellationToken);
    }
}
