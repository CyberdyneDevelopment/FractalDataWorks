using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW078 (FDW-8211): a default result union, which holds no case, is refused.
/// </summary>
/// <remarks>
/// The sources use the unions of the compiled Fdw.Results. The Roslyn these tests run on (5.3.0) cannot parse a union, so no source declares one,
/// switches over one or converts a case to one: valid results come from the factories or from a parameter.
/// </remarks>
public class DefaultResultAnalyzerTests : ResultCodeAnalyzerTestBase<DefaultResultAnalyzer>
{
    /// <summary>The types the rule covers.</summary>
    public static TheoryData<string> Types => ["Result", "Result<string>", "Unsuccessful"];

    [Fact]
    public Task TheCompiledUnionsAreUsedWithNoUnionSyntaxAndAValidResultIsNotReported() => Verify("""
        using Fdw.Results;

        public class Sample
        {
            public Result<string> Typed() => Result<string>.Succeeded("value");

            public Result Untyped() => Result.Succeeded();

            public bool Read(Result<string> typed, Result untyped, Unsuccessful unsuccessful) =>
                typed.IsSuccess && untyped.IsSuccess && unsuccessful.Number == 70001;
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task ADefaultExpressionIsReported(string type) => Verify($$"""
        using Fdw.Results;

        public class Sample
        {
            public {{type}} Made() => {|FDW078:default({{type}})|};
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task ADefaultLiteralIsReportedWhereverTheTypeIsExpected(string type) => Verify($$"""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public {{type}} Returned() => {|FDW078:default|};

            public {{type}} Forced() => {|FDW078:default|}!;

            public {{type}} Arm(bool flag, {{type}} given) => flag ? given : {|FDW078:default|};

            public void Take({{type}} result = {|FDW078:default|})
            {
            }

            public void Pass() => Take({|FDW078:default|});

            public void Local()
            {
                {{type}} local = {|FDW078:default|};
                Take(local);
            }
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task ACreationWithNoArgumentIsReported(string type) => Verify($$"""
        using Fdw.Results;

        public class Sample
        {
            public {{type}} Explicit() => {|FDW078:new {{type}}()|};

            public {{type}} TargetTyped() => {|FDW078:new()|};
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task APrivateFieldOrGetOnlyPropertyThatIsNeverAssignedIsReported(string type) => Verify($$"""
        using Fdw.Results;

        public class Sample
        {
            private {{type}} {|FDW078:_last|};
            private static {{type}} {|FDW078:_shared|};

            public {{type}} {|FDW078:Last|} { get; }

            public {{type}} Read() => _last;

            public {{type}} ReadShared() => _shared;
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AMemberAssignedAnywhereInItsTypeIsNotReported(string type) => Verify($$"""
        using Fdw.Results;

        public class Sample
        {
            private {{type}} _constructed;
            private {{type}} _later;
            private {{type}} _out;
            private {{type}} _ref;
            private {{type}} _refLocal;
            private {{type}} _deconstructed;
            private {{type}} _nested;

            public Sample({{type}} given)
            {
                _constructed = given;
                Got = given;
            }

            public {{type}} Got { get; }

            public {{type}} Read() => _constructed;

            public void Set({{type}} given)
            {
                _later = given;
                Fill(out _out, given);
                Replace(ref _ref, given);
                ref var local = ref _refLocal;
                local = given;
                (_deconstructed, _) = (given, 1);
            }

            private static void Fill(out {{type}} filled, {{type}} given) => filled = given;

            private static void Replace(ref {{type}} replaced, {{type}} given) => replaced = given;

            private sealed class Inner
            {
                public void Set(Sample owner, {{type}} given) => owner._nested = given;
            }
        }
        """);

    [Fact]
    public Task AnInitializedMemberIsNotReported() => Verify("""
        using Fdw.Results;

        public class Sample
        {
            private readonly Result<string> _first = Result<string>.Succeeded("first");
            private static readonly Result _shared = Result.Succeeded();

            public Result<string> Second { get; } = Result<string>.Succeeded("second");

            public bool Read() => _first.IsSuccess && _shared.IsSuccess && Second.IsSuccess;
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AMemberAnotherPartOfTheTypeAssignsIsNotReported(string type) => Verify($$"""
        using Fdw.Results;

        public partial class Sample
        {
            private {{type}} _last;

            public {{type}} Read() => _last;
        }

        public partial class Sample
        {
            public void Set({{type}} given) => _last = given;
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AMemberOfAGenericTypeAssignedThroughAnotherConstructionIsNotReported(string type) => Verify($$"""
        using Fdw.Results;

        public class Sample<TItem>
        {
            private {{type}} _last;

            public {{type}} Read() => _last;

            public static void Set(Sample<int> other, {{type}} given) => other._last = given;
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AMemberOtherCodeCanAssignIsNotReported(string type) => Verify($$"""
        using Fdw.Results;

        public class Sample
        {
            public {{type}} Public;
            internal {{type}} Internal;
            protected {{type}} Protected;

            public {{type}} Settable { get; set; }

            public {{type}} PrivatelySettable { get; private set; }

            public {{type}} Computed => Settable;

            public {{type}} Bodied
            {
                get { return Settable; }
            }
        }

        public interface ISample
        {
            Result<string> Declared { get; }
        }

        public abstract class Base
        {
            public abstract Result<string> Declared { get; }
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task TheNullableTypesDefaultIsNotReported(string type) => Verify($$"""
        using Fdw.Results;

        public class Sample
        {
            private {{type}}? _none;

            public {{type}}? None { get; }

            public {{type}}? Read() => _none;

            public {{type}}? Expression() => default({{type}}?);

            public {{type}}? Literal() => default;

            public {{type}}? Created() => new {{type}}?();

            public void Take({{type}}? result = default)
            {
            }
        }
        """);

    [Fact]
    public Task ADefaultOfAnyOtherTypeIsNotReported() => Verify("""
        using System.Threading;

        namespace Other
        {
            public struct Result
            {
            }

            public struct Result<T>
            {
            }

            public struct Unsuccessful
            {
            }

            public class Sample
            {
                private Result _untyped;
                private Result<string> _typed;

                public Unsuccessful Last { get; }

                public Result Untyped() => default(Result);

                public Result<string> Typed() => default;

                public Unsuccessful Created() => new Unsuccessful();

                public object Read() => (_untyped, _typed);

                public int Number(CancellationToken token = default) => default;

                public T Generic<T>() => default;
            }
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AnOrDefaultCallThatAnswersTheTypeIsReported(string type) => Verify($$"""
        using System.Collections.Generic;
        using System.Linq;
        using Fdw.Results;

        public class Sample
        {
            public {{type}} First(IEnumerable<{{type}}> results) => {|FDW078:results.FirstOrDefault(result => result.IsFailure)|};

            public {{type}} Last(List<{{type}}> results) => {|FDW078:results.LastOrDefault()|};

            public {{type}} Single({{type}}[] results) => {|FDW078:results.SingleOrDefault()|};

            public {{type}} At(IEnumerable<{{type}}> results) => {|FDW078:results.ElementAtOrDefault(2)|};

            public {{type}} Keyed(Dictionary<string, {{type}}> results) => {|FDW078:results.GetValueOrDefault("key")|};
        }
        """);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AnOrDefaultCallGivenTheValueToAnswerOrAnsweringAnotherTypeIsNotReported(string type) => Verify($$"""
        #nullable enable
        using System.Collections.Generic;
        using System.Linq;
        using Fdw.Results;

        public class Sample
        {
            public {{type}} First(IEnumerable<{{type}}> results, {{type}} none) => results.FirstOrDefault(result => result.IsFailure, none);

            public {{type}} Held({{type}}? held, {{type}} none) => held.GetValueOrDefault(none);

            public {{type}} Checked({{type}}? held, {{type}} none) => held.HasValue ? held.GetValueOrDefault() : none;

            public {{type}}? Nullable(IEnumerable<{{type}}?> results) => results.FirstOrDefault();

            public string? Text(IEnumerable<string> texts) => texts.FirstOrDefault();
        }
        """);

    [Fact]
    public Task AFieldOneMethodAssignsAndOthersReadIsNotReported() => Verify("""
        using System.Threading.Tasks;
        using Fdw.Results;

        public class Poller
        {
            private readonly object _gate = new object();
            private Result<int> _last;
            private bool _polled;

            public async Task Poll(Task<Result<int>> source)
            {
                var read = await source.ConfigureAwait(false);
                lock (_gate)
                {
                    _last = read;
                    _polled = true;
                }
            }

            public bool Succeeded()
            {
                lock (_gate)
                {
                    return _polled && _last.IsSuccess;
                }
            }
        }
        """);

    [Fact]
    public Task ADefaultOfAnotherUnionWithTheCaseFailureIsReported() => Verify("""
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
            public Evaluated Made() => {|FDW078:default(Evaluated)|};
        }
        """);
}
