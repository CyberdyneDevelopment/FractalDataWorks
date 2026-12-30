using System;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The code fix of FDW082 (FDW-8772): a Value read on a union <c>Result&lt;T&gt;</c> that a success check guards moves with the check, the check to
/// <c>HasSucceeded(out var v)</c> and the read to <c>v</c>. A test's <c>x.IsSuccess.ShouldBeTrue();</c> or <c>Assert.True(x.IsSuccess);</c> guards
/// the reads after it in its block, and an <c>x.IsFailure</c> no cancel reaches is a check too, written <c>!x.HasSucceeded(out var v)</c>. A name the
/// method already holds gives way to <c>xValue</c>. With several checks, the last one before the reads that is always evaluated is the guard, and
/// the others stay <c>x.IsSuccess</c>. Anything else stays reported, an <c>IsFailure</c> a cancel can pass among it. Compiled against the real Fdw.Results by the pinned Roslyn, which cannot parse a
/// union: the results are parameters, and the reads pass the case to an object parameter, which compiles.
/// </summary>
public class UnionValueReadCodeFixTests
{
    private const string Header = """
        #nullable enable
        using Fdw.Results;

        public static class ShouldExtensions
        {
            public static void ShouldBeTrue(this bool actual)
            {
            }
        }

        public static class Assert
        {
            public static void True(bool condition)
            {
            }
        }

        public class Sample
        {
            private static string Describe(object? value) => value?.ToString() ?? string.Empty;

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReadAGuardOrAnAssertionCoversMovesWithItsCheck()
    {
        await Fix(Header + """
                public string Guarded(Result<string> userResult)
                {
                    if (!userResult.IsSuccess)
                        return string.Empty;
                    return Describe({|FDW082:userResult.Value|});
                }

                public string Chosen(Result<string> count) => count.IsSuccess ? Describe({|FDW082:count.Value|}) : string.Empty;

                public void Asserted(Result<string> read)
                {
                    read.IsSuccess.ShouldBeTrue();
                    var held = {|FDW082:read.Value|};
                    Describe(held);
                    Describe({|FDW082:read.Value|});
                }

                public void Xunit(Result<int> found)
                {
                    Assert.True(found.IsSuccess);
                    Describe({|FDW082:found.Value|});
                }

                public string Claimed(Result<string> claim)
                {
                    if (claim.IsCancelled)
                        return string.Empty;
                    if (claim.IsFailure || {|FDW082:claim.Value|} is null)
                        return string.Empty;
                    return Describe({|FDW082:claim.Value|});
                }

                public string Kept(Result<string> kept)
                {
                    if (kept.IsCancelled)
                        return string.Empty;
                    return !kept.IsFailure ? Describe({|FDW082:kept.Value|}) : string.Empty;
                }

                public string Named(Result<string> settingResult)
                {
                    if (!settingResult.IsSuccess)
                        return string.Empty;
                    object? setting = {|FDW082:settingResult.Value|};
                    return Describe(setting);
                }

                public string Found(Result<string> existing)
                {
                    if (!existing.IsSuccess || {|FDW082:existing.Value|} is not { } found)
                        return existing.IsSuccess ? "missing" : string.Empty;
                    return Describe(found);
                }

                public string Maybe(Result<string> maybe, bool flag)
                {
                    if (!maybe.IsSuccess)
                        return string.Empty;
                    if (flag && maybe.IsSuccess)
                        Describe(null);
                    return Describe({|FDW082:maybe.Value|});
                }

                public void Twice(Result<string> read)
                {
                    read.IsSuccess.ShouldBeTrue();
                    read.IsSuccess.ShouldBeTrue();
                    Describe({|FDW082:read.Value|});
                }
            }
            """, Header + """
                public string Guarded(Result<string> userResult)
                {
                    if (!userResult.HasSucceeded(out var user))
                        return string.Empty;
                    return Describe(user);
                }

                public string Chosen(Result<string> count) => count.HasSucceeded(out var countValue) ? Describe(countValue) : string.Empty;

                public void Asserted(Result<string> read)
                {
                    read.HasSucceeded(out var readValue).ShouldBeTrue();
                    var held = readValue;
                    Describe(held);
                    Describe(readValue);
                }

                public void Xunit(Result<int> found)
                {
                    Assert.True(found.HasSucceeded(out var foundValue));
                    Describe(foundValue);
                }

                public string Claimed(Result<string> claim)
                {
                    if (claim.IsCancelled)
                        return string.Empty;
                    if (!claim.HasSucceeded(out var claimValue) || claimValue is null)
                        return string.Empty;
                    return Describe(claimValue);
                }

                public string Kept(Result<string> kept)
                {
                    if (kept.IsCancelled)
                        return string.Empty;
                    return kept.HasSucceeded(out var keptValue) ? Describe(keptValue) : string.Empty;
                }

                public string Named(Result<string> settingResult)
                {
                    if (!settingResult.HasSucceeded(out var settingResultValue))
                        return string.Empty;
                    object? setting = settingResultValue;
                    return Describe(setting);
                }

                public string Found(Result<string> existing)
                {
                    if (!existing.HasSucceeded(out var existingValue) || existingValue is not { } found)
                        return existing.IsSuccess ? "missing" : string.Empty;
                    return Describe(found);
                }

                public string Maybe(Result<string> maybe, bool flag)
                {
                    if (!maybe.HasSucceeded(out var maybeValue))
                        return string.Empty;
                    if (flag && maybe.IsSuccess)
                        Describe(null);
                    return Describe(maybeValue);
                }

                public void Twice(Result<string> read)
                {
                    read.IsSuccess.ShouldBeTrue();
                    read.HasSucceeded(out var readValue).ShouldBeTrue();
                    Describe(readValue);
                }
            }
            """, passes: 10);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReadNoCheckGuardsStaysReported()
    {
        var source = Header + """
                public void Before(Result<string> read)
                {
                    Describe({|FDW082:read.Value|});
                    read.IsSuccess.ShouldBeTrue();
                    Describe({|FDW082:read.Value|});
                }

                public string Unchecked(Result<string> read) => Describe({|FDW082:read.Value|});

                public void Asked(Result<string> read)
                {
                    if (read.IsSuccess.Equals(true))
                        Describe({|FDW082:read.Value|});
                }

                public string Unruled(Result<string> described)
                {
                    if (described.IsFailure)
                        return string.Empty;
                    return Describe({|FDW082:described.Value|});
                }

                public string Untyped(Result read) => read.IsSuccess ? Describe({|FDW082:read.Value|}) : string.Empty;

                public string Called(Result<string> read) => Make(read).IsSuccess ? Describe({|FDW082:Make(read).Value|}) : string.Empty;

                private static Result<string> Make(Result<string> read) => read;
            }
            """;

        await Fix(source, source, passes: 0);
    }

    private const string TestHeader = """
        #nullable enable
        using Fdw.Results;
        using Fdw.Results.Testing;

        namespace Fdw.Results.Testing
        {
            public static class ResultShouldExtensions
            {
                public static T ShouldHaveSucceeded<T>(this Result<T> result) => default!;
            }
        }

        public class Sample
        {
            private static string Describe(object? value) => value?.ToString() ?? string.Empty;

            private static Result<string> Make(Result<string> read) => read;

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task InATestProjectAnUncheckedReadAssertsTheSuccess()
    {
        await Fix(TestHeader + """
                public string Unchecked(Result<string> read) => Describe({|FDW082:read.Value|});

                public string Called(Result<string> read) => Describe({|FDW082:Make(read).Value|});

                public int Suppressed(Result<string> held) => {|FDW082:held.Value|}!.GetHashCode();
            }
            """, TestHeader + """
                public string Unchecked(Result<string> read) => Describe(read.ShouldHaveSucceeded());

                public string Called(Result<string> read) => Describe(Make(read).ShouldHaveSucceeded());

                public int Suppressed(Result<string> held) => held.ShouldHaveSucceeded()!.GetHashCode();
            }
            """, passes: 3);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task InATestProjectACheckedVariableOrAnExpectedNullStaysReported()
    {
        var source = TestHeader + """
                public bool Failed(Result<string> read) => !read.IsSuccess && {|FDW082:read.Value|} is null;

                public bool Compared(Result<string> read) => {|FDW082:Make(read).Value|} == null;

                public bool Cancelled(Result<string> read) => read.IsCancelled || {|FDW082:read.Value|} is not null;
            }
            """;

        await Fix(source, source, passes: 0);
    }

    private static async Task Fix(string source, string fixedSource, int passes)
    {
        var test = new CSharpCodeFixTest<UnionValueReadAnalyzer, UnionValueReadCodeFixProvider, DefaultVerifier>
        {
            TestCode = Lf(source),
            FixedCode = Lf(fixedSource),
            ReferenceAssemblies = FdwTestReferences.Framework,
            NumberOfIncrementalIterations = passes,
            NumberOfFixAllIterations = passes == 0 ? 0 : 1,
        };

        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        if (passes == 0)
        {
            test.FixedState.MarkupHandling = MarkupMode.Allow;
        }

        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    // Why the line ends are normalized: a raw string takes the line endings of the file it is in, and the fix writes the document's.
    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
