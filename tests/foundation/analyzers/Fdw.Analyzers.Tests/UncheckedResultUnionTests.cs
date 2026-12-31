using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW012 (FDW-8868): a Result or Result&lt;T&gt; that is discarded or never read is reported, and the union's own reads (HasSucceeded, PassUp, WithoutValue) count as reading it.
/// </summary>
public class UncheckedResultUnionTests : ResultCodeAnalyzerTestBase<UncheckedResultAnalyzer>
{
    private const string Rule = UncheckedResultAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionThatIsDiscardedOrNeverReadReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public void Discarded()
                {
                    {|FDW012:Make();|}
                }

                public void NeverRead()
                {
                    {|FDW012:var made = Make();|}
                }

                private static Result<int> Make() => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionReadThroughItsOwnMembersIsNotReported()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public Result Read()
                {
                    var made = Make();
                    if (!made.HasSucceeded(out var value))
                        return made.WithoutValue();

                    return value > 0 ? Result.Succeeded() : made.WithoutValue();
                }

                public Result<string> Passed()
                {
                    var made = Make();
                    return made.PassUp<string>();
                }

                private static Result<int> Make() => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ADiscardedCallToAMethodThatKeepsItsRefusalIsNotReported()
    {
        // FDW-8872, r756: a domain provider attaches inside the DI factory that builds it; Register<T> keeps its refusal and the start check
        // answers it (FDW-8314), so the factory need not read the result. A method that states nothing is still reported.
        await Verify("""
            using Fdw.Results;

            public class Domain
            {
                [RefusalKept]
                public Result Attach(string name) => Result.Succeeded();

                public Result Detach(string name) => Result.Succeeded();
            }

            public class Service
            {
                public Domain Build()
                {
                    var domain = new Domain();
                    domain.Attach("x");
                    var attached = domain.Attach("y");
                    {|FDW012:domain.Detach("z");|}
                    return domain;
                }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionHandedOnIsNotReported()
    {
        // FDW-8872, r756: PipelineDisabler and ComputeSetRunner (`return r;` as the statement), DefaultWorkspaceFounding and OpenRunRecords (a
        // ternary), UiFeedbackAnswerers and PushdownScope (a dictionary), UiFeedbackService (an array), RoleHolderSessions (keep-first), ApiClientBase (Chain).
        await Verify("""
            using System.Collections.Generic;
            using Fdw.Results;

            public class Service
            {
                private readonly Dictionary<int, Result<int>> _held = new();

                public Result Returned()
                {
                    var made = Make();
                    return made;
                }

                public Result Ternary(Result first)
                {
                    var made = Make();
                    return !first.IsSuccess ? first : made;
                }

                public void Stored(int key)
                {
                    var read = Read();
                    _held[key] = read;
                }

                public int InAnArray()
                {
                    var one = Read();
                    var two = Read();
                    var count = 0;
                    foreach (var each in new[] { one, two })
                        if (each.IsSuccess) count++;

                    return count;
                }

                public Result KeptFirst(Result first)
                {
                    var made = Make();
                    if (first.IsSuccess) first = made;
                    return first;
                }

                private static Result Make() => Result.Succeeded();

                private static Result<int> Read() => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionOnlyComparedIsStillReported()
    {
        // A member the rule does not count is not a read, and the value itself is not handed on.
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public string? Described()
                {
                    {|FDW012:var made = Make();|}
                    return made.ToString();
                }

                private static Result Make() => Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultReadByASwitchStatementIsRead()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public int Read()
                {
                    var made = Make();
                    switch (made)
                    {
                        case { IsSuccess: true }:
                            return 1;
                        default:
                            return 0;
                    }
                }

                private static Result<int> Make() => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnotherUnionWithTheCaseFailureReportsWhenItIsDropped()
    {
        await Verify("""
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

            public class Service
            {
                public void Discarded()
                {
                    {|FDW012:Make();|}
                }

                private static Evaluated Make() => new Evaluated("met");
            }
            """, Rule);
    }
}
