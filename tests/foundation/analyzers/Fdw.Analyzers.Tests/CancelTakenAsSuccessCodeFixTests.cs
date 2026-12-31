using System;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The code fix of FDW075 (FDW-7885) is FDW074's: it puts the cancel pass-up guard first, <c>if (x.IsCancelled) return x;</c>
/// (<c>return x.PassUp&lt;T&gt;();</c> where the types differ), before the outermost statement that checks x, so a cancel never reaches the success it
/// was answered with nor the success path after the exit it skipped. Where the function does not return a result no fix is offered and FDW075 stays.
/// </summary>
public class CancelTakenAsSuccessCodeFixTests
{
    private const string Header = """
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        public class Service
        {
            private readonly IOrderService _orders;

            private int _count;

            public Service(IOrderService orders)
            {
                _orders = orders;
            }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheGuardGoesBeforeASuccessACancelReaches()
    {
        await Fix(Header + """
                public Result<string> Arm(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    return placed.IsFailure ? new Result<string>(Failure.From(OrderLog.Refused(logger))) : {|FDW075:Result<string>.Succeeded("placed")|};
                }
            }
            """, Header + """
                public Result<string> Arm(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled) return placed.PassUp<string>();

                    return placed.IsFailure ? new Result<string>(Failure.From(OrderLog.Refused(logger))) : Result<string>.Succeeded("placed");
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheGuardGoesBeforeAnExitACancelSkips()
    {
        await Fix(Header + """
                public Result<int> Acts(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if ({|FDW075:placed.IsFailure|})
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    _count++;
                    return placed;
                }
            }
            """, Header + """
                public Result<int> Acts(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled) return placed;

                    if (placed.IsFailure)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    _count++;
                    return placed;
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheGuardGoesBeforeAnArmACancelTakes()
    {
        await Fix(Header + """
                public Result<int> Loaded(bool staged)
                {
                    var loaded = _orders.Place("x");
                    return loaded.IsFailure || !staged ? loaded : {|FDW075:Sweep()|};
                }

                private Result<int> Sweep() => _orders.Place("sweep");
            }
            """, Header + """
                public Result<int> Loaded(bool staged)
                {
                    var loaded = _orders.Place("x");
                    if (loaded.IsCancelled) return loaded;

                    return loaded.IsFailure || !staged ? loaded : Sweep();
                }

                private Result<int> Sweep() => _orders.Place("sweep");
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFunctionThatDoesNotReturnAResultIsLeftForAPerson()
    {
        var source = Header + """
                public void Acts(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if ({|FDW075:placed.IsFailure|})
                    {
                        OrderLog.Refused(logger);
                        return;
                    }

                    _count++;
                }
            }
            """;

        await Fix(source, source, remains: true);
    }

    // Why the markup mode: for the fixed source the framework ignores the diagnostics the provider can fix, as it expects them fixed; a source the
    // fix cannot change still has them, and the test says so.
    private static async Task Fix(string source, string fixedSource, bool remains = false)
    {
        var test = new CSharpCodeFixTest<CancelTakenAsSuccessAnalyzer, CancelRebuiltAsFailureCodeFixProvider, DefaultVerifier>
        {
            TestCode = Lf(source),
            FixedCode = Lf(fixedSource),
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n\n[*.cs]\ndotnet_diagnostic.FDW075.severity = error\n"));
        if (remains)
        {
            test.FixedState.MarkupHandling = MarkupMode.Allow;
        }

        var library = test.TestState.AdditionalProjects["Library"];
        library.Sources.Add(("/Library/Library.cs", Lf(ResultCodeSources.Library)));
        library.ReferenceAssemblies = FdwTestReferences.Framework;
        library.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.TestState.AdditionalProjectReferences.Add("Library");

        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    // Why the line ends are normalized: a raw string takes the line endings of the file it is in, and the fix writes the document's.
    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
