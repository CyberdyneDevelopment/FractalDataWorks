using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW082 (FDW-8772): a read of Value on a result union, which is the case it holds and not its payload, is refused.
/// </summary>
/// <remarks>
/// The sources use the unions of the compiled Fdw.Results. The Roslyn these tests run on (5.3.0) cannot parse a union, so no source declares one or
/// tests a case by pattern: results come from the factories or from a parameter, and the union's Value is read as the compiled property it is.
/// </remarks>
public class UnionValueReadAnalyzerTests : ResultCodeAnalyzerTestBase<UnionValueReadAnalyzer>
{
    /// <summary>The union types the rule covers, as a parameter's type.</summary>
    public static TheoryData<string> Unions => ["Result", "Result<string>", "Unsuccessful"];

    [Theory]
    [MemberData(nameof(Unions))]
    public Task EveryReadThatStillCompilesIsReported(string type) => Verify($$"""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public bool Present({{type}} r) => {|FDW082:r.Value|} is { } value && value.GetHashCode() > 0;

            public bool Absent({{type}} r) => {|FDW082:r.Value|} is null;

            public string Said({{type}} r) => Describe({|FDW082:r.Value|});

            public object Kept({{type}} r)
            {
                var held = {|FDW082:r.Value|};
                return held!;
            }

            private static string Describe(object? value) => value?.ToString() ?? string.Empty;
        }
        """);

    [Theory]
    [MemberData(nameof(Unions))]
    public Task AConditionalReadAndAPropertyPatternAreReported(string type) => Verify($$"""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public object? Conditional({{type}}? r) => r?{|FDW082:.Value|};

            public bool Pattern({{type}} r) => r is { {|FDW082:Value|}: null };
        }
        """);

    [Fact]
    public Task TheWaysToReachThePayloadAreNotReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public string Succeeded(Result<string> r) => r.HasSucceeded(out var value) ? value! : string.Empty;

            public string Payload(Success<string> success) => success.Value;

            public Result<string> Nullable(Result<string>? r) => r!.Value;

            public string Named(Result<string> r) => nameof(r.Value);

            public bool Flags(Result<string> r, Result untyped) => r.IsSuccess && untyped.IsFailure;
        }
        """);

    [Fact]
    public Task AValueOfAnyOtherTypeNamedResultIsNotReported() => Verify("""
        #nullable enable
        namespace Other
        {
            public struct Result<T>
            {
                public object? Value => null;
            }

            public class Sample
            {
                public bool Absent(Result<string> r) => r.Value is null;
            }
        }
        """);

    [Fact]
    public Task AReadOnAnotherUnionWithTheCaseFailureIsReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        // The shape the compiler gives a union with the case Failure; these tests' Roslyn cannot parse one.
        [System.Runtime.CompilerServices.Union]
        public struct Evaluated
        {
            public Evaluated(Failure failure) => Value = failure;

            public Evaluated(string met) => Value = met;

            public object? Value { get; }
        }

        public class Sample
        {
            public bool Absent(Evaluated answer) => {|FDW082:answer.Value|} is null;
        }
        """);
}
