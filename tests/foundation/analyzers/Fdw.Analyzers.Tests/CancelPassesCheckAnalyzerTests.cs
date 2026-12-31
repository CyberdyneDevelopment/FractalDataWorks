using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW070 (FDW-6062): a check of a result that lets a cancelled result through, judged as Fdw.Results answers once a cancel is not a failure
/// (FDW-6067): <c>IsFailure</c> and <c>Error</c> are then false for a cancel, so they prove a failure when true and nothing about a success
/// when false. The shapes reported: a success branch that FDW013 accepts only through a later failure check a cancel passes; a FailureReason()
/// read behind a check a cancel passes; a dispatch through ResultTypes by <c>FailureResultCode()</c> (not by <c>ResultCode()</c>, the key
/// Fdw.Results documents, FDW-6663) that a cancel reaches, where it finds no option. A Value read is FDW082's, not this
/// rule's. The rule ships disabled.
/// </summary>
public class CancelPassesCheckAnalyzerTests : ResultCodeAnalyzerTestBase<CancelPassesCheckAnalyzer>
{
    private const string Rule = CancelPassesCheckAnalyzer.DiagnosticId;

    private const string Header = """
        using Fdw.Results;
        using Orders;

        public class Service
        {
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
    public void TheRuleShipsDisabledAsAnError()
    {
        var descriptor = new CancelPassesCheckAnalyzer().SupportedDiagnostics.Single();

        Assert.Equal(Rule, descriptor.Id);
        Assert.False(descriptor.IsEnabledByDefault);
        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheRuleIsSilentUntilADomainSwitchesItOn()
    {
        await VerifySwitch(Header + """
                public string Run()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return {|FDW070:placed.FailureReason()|}.Message;
                    }

                    return string.Empty;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessBranchWhoseOtherPathOnlyAFailureCheckHandlesReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Run()
                {
                    var placed = _orders.Place("x");
                    {|FDW070:if|} (placed.IsSuccess)
                    {
                        _count++;
                    }

                    if (placed.IsFailure)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessBranchWhoseOtherPathACancelCannotPassIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> NotSuccess()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        _count++;
                    }

                    if (!placed.IsSuccess)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<int> FailureAndCancel()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        _count++;
                    }

                    if (placed.IsCancelled)
                    {
                        return placed;
                    }

                    if (placed.IsFailure)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<int> PassedUp()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        _count++;
                    }

                    if (placed.IsFailure)
                    {
                        _count--;
                    }

                    return placed;
                }

                public Result<int> Otherwise()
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
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ADispatchByTheFailureCodeThatACancelReachesReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> AfterSuccess(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        return Result<string>.Succeeded("placed");
                    }

                    return ResultTypes.ByCode({|FDW070:placed.FailureResultCode()|}).Process<string>(placed, new ResultContext());
                }

                public Result<string> NotSuccess(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return ResultTypes.ByCode({|FDW070:placed.FailureResultCode()|}).Process<string>(placed, new ResultContext());
                    }

                    return Result<string>.Succeeded("placed");
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ADispatchByTheFailureCodeThatOnlyAFailureReachesIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> InTheFailureBranch(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsFailure)
                    {
                        return ResultTypes.ByCode(placed.FailureResultCode()).Process<string>(placed, new ResultContext());
                    }

                    return Result<string>.Succeeded("placed");
                }

                public Result<string> AfterTheCancelIsPassedUp(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return placed.PassUp<string>();
                    }

                    if (placed.IsSuccess)
                    {
                        return Result<string>.Succeeded("placed");
                    }

                    return ResultTypes.ByCode(placed.FailureResultCode()).Process<string>(placed, new ResultContext());
                }

                public Result<string> ByTheCancelledCode(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return ResultTypes.ByCode(placed.CancelledResultCode()).Process<string>(placed, new ResultContext());
                    }

                    return Result<string>.Succeeded("placed");
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ADispatchByTheResultCodeIsNotReportedWhereverACancelReachesIt()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> AfterSuccess(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        return Result<string>.Succeeded("placed");
                    }

                    return ResultTypes.ByCode(placed.ResultCode()).Process<string>(placed, new ResultContext());
                }

                public Result<string> NotSuccess(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return ResultTypes.ByCode(placed.ResultCode()).Process<string>(placed, new ResultContext());
                    }

                    return Result<string>.Succeeded("placed");
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheDispatchMessageSaysToDispatchByTheResultCode()
    {
        await VerifyMessages(
            Header + """
                public Result<string> AfterSuccess(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        return Result<string>.Succeeded("placed");
                    }

                    return ResultTypes.ByCode({|#0:placed.FailureResultCode()|}).Process<string>(placed, new ResultContext());
                }
            }
            """,
            ResultCodeSources.Library,
            [Rule],
            new DiagnosticResult(Rule, DiagnosticSeverity.Error)
                .WithLocation(0)
                .WithMessage("A cancel of 'placed' reaches this dispatch, where FailureResultCode() answers nothing and no option handles it: pass the cancel up first, or dispatch it by ResultCode()"));
    }

    // FDW-7353: a check on the variable's earlier result says nothing about the result assigned to it later.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckAboveAReassignmentDoesNotKeepTheCancelOut()
    {
        await VerifyWithLibrary(Header + """
                public string Reassigned()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                        return string.Empty;

                    placed = _orders.Place("y");
                    if (!placed.IsSuccess)
                    {
                        return {|FDW070:placed.FailureReason()|}.Message;
                    }

                    return string.Empty;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-8864: on the 2.0 line every result is a union, and this rule must see one. This test failed before the
    // cancel helpers read IsAnyResult and the union producers.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessBranchOfAUnionWhoseOtherPathOnlyAFailureCheckHandlesReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                private int _count;

                public Result<int> Run(IOrderOperations orders)
                {
                    var placed = orders.Count("x");
                    {|FDW070:if|} (placed.IsSuccess)
                    {
                        _count++;
                    }

                    if (placed.IsFailure)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(_count);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
