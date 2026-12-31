using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>FDW079 (FDW-8211): a success given a value that may be null, which should be a None.</summary>
public class NullSuccessValueAnalyzerTests : ResultCodeAnalyzerTestBase<NullSuccessValueAnalyzer>
{
    [Fact]
    public Task TheNullLiteralIsReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result<string> Text() => Result<string>.Succeeded({|FDW079:null|});

            public Result<int?> Number() => Result<int?>.Succeeded({|FDW079:null|});
        }
        """);

    [Fact]
    public Task ADefaultOfAReferenceTypeOrANullableValueTypeIsReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result<string> Typed() => Result<string>.Succeeded({|FDW079:default(string)|});

            public Result<string> Literal() => Result<string>.Succeeded({|FDW079:default|});

            public Result<int?> Number() => Result<int?>.Succeeded({|FDW079:default(int?)|});
        }
        """);

    [Fact]
    public Task ANullableValuePassedUncheckedIsReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result<string> Given(string? name) => Result<string>.Succeeded({|FDW079:name|});

            public Result<string?> Kept(string? name) => Result<string?>.Succeeded({|FDW079:name|});

            public Result<string> Found(string? name)
            {
                var found = name;
                return Result<string>.Succeeded({|FDW079:found|});
            }
        }
        """);

    [Fact]
    public Task AnAbsentValueForcedWithABangIsReported() => Verify("""
        #nullable enable
        using System.Collections.Generic;
        using System.Linq;
        using Fdw.Results;

        public interface IRow { }

        public class Sample<TRow> where TRow : IRow
        {
            public Result<TRow> Default() => Result<TRow>.Succeeded({|FDW079:default!|});

            public Result<string> Null() => Result<string>.Succeeded({|FDW079:null!|});

            public Result<TRow> Branch(bool found, TRow row) => Result<TRow>.Succeeded({|FDW079:found ? row : default!|});

            public Result<TRow> First(IReadOnlyList<TRow> rows) => Result<TRow>.Succeeded({|FDW079:rows.FirstOrDefault()!|});

            public Result<TRow> Held(IReadOnlyDictionary<int, TRow> rows) => Result<TRow>.Succeeded({|FDW079:rows.GetValueOrDefault(1)!|});
        }

        public class Unconstrained<T>
        {
            public Result<T> Default() => Result<T>.Succeeded({|FDW079:default!|});
        }
        """);

    [Fact]
    public Task AValueThatIsNeverAbsentIsNotReportedThroughABang() => Verify("""
        #nullable enable
        using System.Collections.Generic;
        using System.Linq;
        using Fdw.Results;

        public class Sample<TNumber> where TNumber : struct
        {
            public Result<TNumber> Default() => Result<TNumber>.Succeeded(default);

            public Result<string> Fallback(IReadOnlyList<string> names) => Result<string>.Succeeded(names.FirstOrDefault("none"));

            public Result<int> Count(IReadOnlyList<int> counts) => Result<int>.Succeeded(counts.FirstOrDefault());

            public Result<string> Branch(bool found, string name) => Result<string>.Succeeded(found ? name : "none");
        }
        """);

    [Fact]
    public Task EveryOverloadIsReported() => Verify("""
        #nullable enable
        using Fdw.Messages;
        using Fdw.Results;
        using Fdw.Results.Abstractions;

        public class Sample
        {
            public Result<string> WithMessages(string? name, IGenericMessage message) =>
                Result<string>.Succeeded({|FDW079:name|}, message);

            public Result<string> WithCode(string? name, IResultCode code) =>
                Result<string>.Succeeded({|FDW079:name|}, code);

            public Result<string> WithStatus(string? name, IResultStatus status, IGenericMessage message) =>
                Result<string>.Succeeded({|FDW079:name|}, status, message);

            public Result<string> Named(string? name, IResultCode code) =>
                Result<string>.Succeeded(code: code, value: {|FDW079:name|});
        }
        """);

    [Fact]
    public Task AValueCheckedForNullFirstIsNotReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result<string> Ternary(string? name) => name is null ? Result<string>.NoValue() : Result<string>.Succeeded(name);

            public Result<string> Guarded(string? name)
            {
                if (name is null)
                    return Result<string>.NoValue();

                return Result<string>.Succeeded(name);
            }
        }
        """);

    [Fact]
    public Task AValueThatCannotBeNullIsNotReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result<string> Text(string name) => Result<string>.Succeeded(name);

            public Result<int> Number() => Result<int>.Succeeded(default);

            public Result<int?> Some(int count) => Result<int?>.Succeeded(count);
        }
        """);

    // FDW-8862: the `!` is always NotNull, so the rule reads the expression under it.
    [Fact]
    public Task AMaybeNullValueForcedWithABangIsReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Snapshot { }

        public class Sample
        {
            public Result<string> Forced(string? name) => Result<string>.Succeeded({|FDW079:name!|});

            public Result<string> Parenthesized(string? name) => Result<string>.Succeeded({|FDW079:((name))!|});

            public Result<Snapshot> Read(string json)
            {
                var snapshot = Find(json);
                return Result<Snapshot>.Succeeded({|FDW079:snapshot!|});
            }

            private static Snapshot? Find(string key) => key.Length == 0 ? null : new Snapshot();

            // A None of a type that can hold null answers HasSucceeded true with no value, so the value is not proved there.
            public Result<string> Passed(Result<string> read) =>
                read.HasSucceeded(out var value) ? Result<string>.Succeeded({|FDW079:value!|}) : read;
        }
        """);

    [Fact]
    public Task AValueProvedBeforeItsBangIsNotReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            private string? _held;

            public Result<string> Checked(string? name)
            {
                if (name is null)
                    return Result<string>.NoValue();

                return Result<string>.Succeeded(name!);
            }

            public Result<string> Held()
            {
                if (_held is null)
                    return Result<string>.NoValue();

                return Result<string>.Succeeded(_held!);
            }

            public Result<string> Passed(Result<string> read) =>
                read.HasSucceeded(out var value) && value is not null ? Result<string>.Succeeded(value!) : read;
        }
        """);

    [Fact]
    public Task NoValueAndTheOtherSucceededAreNotReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public static class Other
        {
            public static int Succeeded(string? value) => value?.Length ?? 0;
        }

        public class Sample
        {
            public Result<string> None() => Result<string>.NoValue();

            public Result Untyped() => Result.Succeeded();

            public int Elsewhere() => Other.Succeeded(null);
        }
        """);

    [Fact]
    public Task AVariableWhereNullableAnalysisIsOffIsNotReported() => Verify("""
        #nullable disable
        using Fdw.Results;

        public class Sample
        {
            public Result<string> Given(string name) => Result<string>.Succeeded(name);
        }
        """);
}
