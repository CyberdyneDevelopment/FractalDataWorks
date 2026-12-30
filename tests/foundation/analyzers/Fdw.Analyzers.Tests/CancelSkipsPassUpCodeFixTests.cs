using System;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The code fix of FDW072 (FDW-7042): <c>x.IsFailure</c> that decides x is passed up becomes <c>!x.IsSuccess</c> (<c>!x.IsFailure</c> becomes
/// <c>x.IsSuccess</c>), in a guard, a conditional and a selector. A <c>FailureReason()</c> read in the branch the rewrite opens to a cancel is put
/// behind its own <c>if (x.IsFailure)</c> (FDW-5420); one that cannot be (in a declaration, in the statement that passes x up) leaves the guard
/// as it is, still reported. The framework applies the fix one diagnostic at a time and through Fix All in the document, the project and the
/// solution, compiled against the real Fdw assemblies.
/// </summary>
public class CancelSkipsPassUpCodeFixTests
{
    private const string Header = """
        using System.Collections.Generic;
        using System.Linq;
        using Fdw.Results;
        using Orders;

        public class Service
        {
            private readonly List<string> _reasons = new List<string>();

            private int _count;

            private readonly IOrderService _orders;

            public Service(IOrderService orders)
            {
                _orders = orders;
            }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task EachShapeIsRewrittenToNotIsSuccess()
    {
        await Fix(Header + """
                public Result<int> Returned()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }

                public Result<int> InTheElse()
                {
                    var placed = _orders.Place("x");
                    if (!{|FDW072:placed.IsFailure|})
                    {
                        _count++;
                    }
                    else
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<string> Conditional()
                {
                    var placed = _orders.Place("x");
                    return {|FDW072:placed.IsFailure|} ? placed.PassUp<string>() : Result<string>.Succeeded("placed");
                }

                public Result<int> Picked(IReadOnlyList<Result<int>> all)
                {
                    if (all.Any(r => !r.IsSuccess))
                    {
                        return all.First(r => {|FDW072:r.IsFailure|});
                    }

                    return Result<int>.Succeeded(all.Count);
                }
            }
            """, Header + """
                public Result<int> Returned()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }

                public Result<int> InTheElse()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        _count++;
                    }
                    else
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<string> Conditional()
                {
                    var placed = _orders.Place("x");
                    return !placed.IsSuccess ? placed.PassUp<string>() : Result<string>.Succeeded("placed");
                }

                public Result<int> Picked(IReadOnlyList<Result<int>> all)
                {
                    if (all.Any(r => !r.IsSuccess))
                    {
                        return all.First(r => !r.IsSuccess);
                    }

                    return Result<int>.Succeeded(all.Count);
                }
            }
            """);
    }

    // FDW-7879: an endpoint's send of x then return is a pass-up, so its guard becomes !x.IsSuccess and a cancel is answered too.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnEndpointSendOfTheResultIsRewrittenToNotIsSuccess()
    {
        await Fix(Header + """
                private Sender Send { get; } = new Sender();

                public async System.Threading.Tasks.Task Sent()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        await Send.ResultAsync(ResultHttpStatusMapper.Answer(placed.WithoutValue(), null));
                        return;
                    }

                    _count++;
                }
            }

            public class Sender
            {
                public System.Threading.Tasks.Task ResultAsync(object answer) => System.Threading.Tasks.Task.CompletedTask;
            }

            public static class ResultHttpStatusMapper
            {
                public static object Answer(Result result, object context) => result;
            }
            """, Header + """
                private Sender Send { get; } = new Sender();

                public async System.Threading.Tasks.Task Sent()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        await Send.ResultAsync(ResultHttpStatusMapper.Answer(placed.WithoutValue(), null));
                        return;
                    }

                    _count++;
                }
            }

            public class Sender
            {
                public System.Threading.Tasks.Task ResultAsync(object answer) => System.Threading.Tasks.Task.CompletedTask;
            }

            public static class ResultHttpStatusMapper
            {
                public static object Answer(Result result, object context) => result;
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureReasonReadInTheBranchGetsItsOwnIsFailure()
    {
        await Fix(Header + """
                public Result<int> Run()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        _reasons.Add(placed.FailureReason().Message);
                        _count++;
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }
            }
            """, Header + """
                public Result<int> Run()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        if (placed.IsFailure)
                        {
                            _reasons.Add(placed.FailureReason().Message);
                        }
                        _count++;
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReadAlreadyBehindItsOwnIsFailureIsNotGuardedTwice()
    {
        await Fix(Header + """
                public Result<int> Run()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        if (placed.IsFailure)
                        {
                            _reasons.Add(placed.FailureReason().Message);
                        }

                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }
            }
            """, Header + """
                public Result<int> Run()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        if (placed.IsFailure)
                        {
                            _reasons.Add(placed.FailureReason().Message);
                        }

                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReadThatCannotStandBehindItsOwnIsFailureLeavesTheGuardForAPerson()
    {
        var source = Header + """
                public Result<int> Declared()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        var reason = placed.FailureReason();
                        _reasons.Add(reason.Message);
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<string> InThePassUp()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed.PassUp<string>().Caused(placed.FailureReason());
                    }

                    return Result<string>.Succeeded("placed");
                }
            }
            """;

        await Fix(source, source, remains: true);
    }

    // Why the markup mode: for the fixed source the framework ignores the diagnostics the provider can fix, as it expects them fixed; a source
    // the fix cannot change still has them, and the test says so.
    private static async Task Fix(string source, string fixedSource, bool remains = false)
    {
        var test = new CSharpCodeFixTest<CancelSkipsPassUpAnalyzer, CancelSkipsPassUpCodeFixProvider, DefaultVerifier>
        {
            TestCode = Lf(source),
            FixedCode = Lf(fixedSource),
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n\n[*.cs]\ndotnet_diagnostic.FDW072.severity = error\n"));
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
