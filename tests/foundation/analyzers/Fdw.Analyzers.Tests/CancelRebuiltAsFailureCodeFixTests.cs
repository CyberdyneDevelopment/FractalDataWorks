using System;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The code fix of FDW074 (FDW-7824) puts the cancel pass-up guard first: <c>if (x.IsCancelled) return x;</c> where
/// the result types match, <c>return x.PassUp&lt;T&gt;();</c> where they differ. It goes before the outermost statement that checks x, and
/// two failures behind the same check get one guard. Where the function does not return a result no fix is offered and FDW074 stays. The
/// framework applies the fix one diagnostic at a time and through Fix All, compiled against the real Fdw assemblies.
/// </summary>
public class CancelRebuiltAsFailureCodeFixTests
{
    private const string Header = """
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        public class Service
        {
            private readonly IOrderService _orders;

            public Service(IOrderService orders)
            {
                _orders = orders;
            }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheGuardPassesTheResultUpWhereTheTypesMatch()
    {
        await Fix(Header + """
                public Result<int> Run(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return new Result<int>({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                    }

                    return placed;
                }
            }
            """, Header + """
                public Result<int> Run(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled) return placed;

                    if (!placed.IsSuccess)
                    {
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    }

                    return placed;
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheGuardConvertsTheResultWhereTheTypesDiffer()
    {
        await Fix(Header + """
                public Result<string> Arm(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    return placed.IsSuccess ? Result<string>.Succeeded("placed") : new Result<string>({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                }
            }
            """, Header + """
                public Result<string> Arm(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled) return placed.PassUp<string>();

                    return placed.IsSuccess ? Result<string>.Succeeded("placed") : new Result<string>(Failure.From(OrderLog.Refused(logger)));
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TwoFailuresBehindOneCheckGetOneGuard()
    {
        await Fix(Header + """
                public Result<int> Run(ILogger logger, bool strict)
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        if (strict)
                        {
                            return new Result<int>({|FDW074:Failure.From(OrderLog.Missing(logger))|});
                        }

                        return new Result<int>({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                    }

                    return placed;
                }
            }
            """, Header + """
                public Result<int> Run(ILogger logger, bool strict)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled) return placed;

                    if (!placed.IsSuccess)
                    {
                        if (strict)
                        {
                            return new Result<int>(Failure.From(OrderLog.Missing(logger)));
                        }

                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    }

                    return placed;
                }
            }
            """, iterations: 1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFunctionThatDoesNotReturnAResultIsLeftForAPerson()
    {
        var source = Header + """
                public (bool, Result) Check(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return (false, new Result({|FDW074:Failure.From(OrderLog.Refused(logger))|}));

                    return (true, Result.Succeeded());
                }
            }
            """;

        await Fix(source, source, remains: true);
    }

    // Why the markup mode: for the fixed source the framework ignores the diagnostics the provider can fix, as it expects them fixed; a source
    // the fix cannot change still has them, and the test says so. Why the iterations: one guard can clear several diagnostics at once.
    private static async Task Fix(string source, string fixedSource, bool remains = false, int? iterations = null)
    {
        var test = new CSharpCodeFixTest<CancelRebuiltAsFailureAnalyzer, CancelRebuiltAsFailureCodeFixProvider, DefaultVerifier>
        {
            TestCode = Lf(source),
            FixedCode = Lf(fixedSource),
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        if (iterations is { } count)
        {
            test.NumberOfIncrementalIterations = count;
            test.NumberOfFixAllIterations = count;
        }

        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n\n[*.cs]\ndotnet_diagnostic.FDW074.severity = error\n"));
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
