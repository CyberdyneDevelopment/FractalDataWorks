using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The covariance fix (FDW-8212): after the sweep, a Result&lt;D&gt; where a Result is wanted, or where a Result&lt;B&gt; is wanted and D converts to B
/// by reference, is a compile error the fix answers with <c>.WithoutValue()</c> or <c>.As&lt;D, B&gt;()</c>, as 1.x's Result&lt;out T&gt; did
/// with no call.
/// </summary>
public class ResultCovarianceCodeFixTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AValuedResultWhereAPlainOrABaseOneIsWantedIsConverted()
    {
        const string source = """
            using Fdw.Results;

            public class Service
            {
                public Result Plain(Result<int> counted) => {|CS0029:counted|};

                public void Takes(Result result)
                {
                }

                public void Hands(Result<int> counted) => Takes({|CS1503:counted|});

                public Result<object> Widened(Result<string> named) => {|CS0029:named|};
            }
            """;
        const string fixedSource = """
            using Fdw.Results;

            public class Service
            {
                public Result Plain(Result<int> counted) => counted.WithoutValue();

                public void Takes(Result result)
                {
                }

                public void Hands(Result<int> counted) => Takes(counted.WithoutValue());

                public Result<object> Widened(Result<string> named) => named.As<string, object>();
            }
            """;

        var test = new CSharpCodeFixTest<EmptyDiagnosticAnalyzer, ResultCovarianceCodeFixProvider, DefaultVerifier>
        {
            TestCode = source,
            FixedCode = fixedSource,
            ReferenceAssemblies = FdwTestReferences.Framework,
        };
        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    // Why left: an int is not a reference type, so no Result<int> passes as a Result<object>; the error stays for a person.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task AValueTypeWhereAReferenceTypeIsWantedIsLeft()
    {
        const string source = """
            using Fdw.Results;

            public class Service
            {
                public Result<object> Boxed(Result<int> counted) => {|CS0029:counted|};
            }
            """;

        var test = new CSharpCodeFixTest<EmptyDiagnosticAnalyzer, ResultCovarianceCodeFixProvider, DefaultVerifier>
        {
            TestCode = source,
            FixedCode = source,
            ReferenceAssemblies = FdwTestReferences.Framework,
        };
        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.FixedState.MarkupHandling = MarkupMode.Allow;
        await test.RunAsync(TestContext.Current.CancellationToken);
    }
}
