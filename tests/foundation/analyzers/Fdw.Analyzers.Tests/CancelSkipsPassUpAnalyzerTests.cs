using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW072 (FDW-7042): a result passed up behind <c>x.IsFailure</c> while the other path goes on without it. Today <c>IsFailure</c> is
/// <c>!IsSuccess</c>, so a cancel is passed up; once a cancel is not a failure (FDW-6067) it skips the pass-up. Reported: an <c>if</c> or a
/// conditional whose <c>IsFailure</c> picks the path that returns x, converts it (<c>PassUp</c>) or makes it a cause (<c>Caused</c>), and a
/// selector <c>r =&gt; r.IsFailure</c> whose pick is passed up. Not reported: a branch that only logs, counts or reads <c>FailureReason()</c>,
/// a guard a cancel cannot reach, a guard whose other path passes x up too, and a selector whose pick only
/// feeds a log or a count. The rule ships disabled.
/// </summary>
public class CancelSkipsPassUpAnalyzerTests : ResultCodeAnalyzerTestBase<CancelSkipsPassUpAnalyzer>
{
    private const string Rule = CancelSkipsPassUpAnalyzer.DiagnosticId;

    private const string Header = """
        using System.Collections.Generic;
        using System.Linq;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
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
    public void TheRuleShipsDisabledAsAnError()
    {
        var descriptor = new CancelSkipsPassUpAnalyzer().SupportedDiagnostics.Single();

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
                public Result<int> Run()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AGuardThatPassesTheResultUpWhileTheOtherPathGoesOnReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Returned()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }

                public Result<string> Converted()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                        return placed.PassUp<string>();

                    return Result<string>.Succeeded("placed");
                }

                public Result MadeACause(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed.Caused(OrderLog.Refused(logger)).WithoutValue();
                    }

                    return Result.Succeeded();
                }

                public Result<int> Combined(bool strict)
                {
                    var placed = _orders.Place("x");
                    if (strict && {|FDW072:placed.IsFailure|})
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

                public Result InALoop(IReadOnlyList<Result> results)
                {
                    foreach (var result in results)
                    {
                        if ({|FDW072:result.IsFailure|})
                        {
                            return result;
                        }
                    }

                    return Result.Succeeded();
                }

                public Result<string> Conditional()
                {
                    var placed = _orders.Place("x");
                    return {|FDW072:placed.IsFailure|} ? placed.PassUp<string>() : Result<string>.Succeeded("placed");
                }

                public Result<string> ConditionalNegated()
                {
                    var placed = _orders.Place("x");
                    return !{|FDW072:placed.IsFailure|} ? Result<string>.Succeeded("placed") : placed.PassUp<string>();
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASelectorWhosePickIsPassedUpReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> PicksFirst()
                {
                    var a = _orders.Place("a");
                    var b = _orders.Place("b");
                    if (!a.IsSuccess || !b.IsSuccess)
                    {
                        return new[] { a, b }.First(r => {|FDW072:r.IsFailure|});
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<int> PicksFirstOrDefault(IReadOnlyList<Result<int>> all)
                {
                    if (all.Any(r => !r.IsSuccess))
                    {
                        return all.FirstOrDefault(r => {|FDW072:r.IsFailure|});
                    }

                    return Result<int>.Succeeded(all.Count);
                }

                public Result<string> PicksWhereThenSingle(IReadOnlyList<Result<int>> all)
                {
                    if (all.Any(r => !r.IsSuccess))
                    {
                        return all.Where(r => {|FDW072:r.IsFailure|}).Single().PassUp<string>();
                    }

                    return Result<string>.Succeeded("all placed");
                }

                public Result<int> HeldInALocal(IReadOnlyList<Result<int>> all)
                {
                    if (all.Any(r => !r.IsSuccess))
                    {
                        var failed = all.First(r => {|FDW072:r.IsFailure|});
                        return failed;
                    }

                    return Result<int>.Succeeded(all.Count);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ABranchThatOnlyLogsCountsOrReadsTheReasonIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> LogsOnly(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        OrderLog.Refused(logger);
                    }

                    return Result<int>.Succeeded(1);
                }

                public Result<int> CountsOnly()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        _count++;
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<int> ReadsTheReason()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        _reasons.Add(placed.FailureReason().Message);
                    }

                    return Result<int>.Succeeded(_reasons.Count);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7879: an endpoint passes x up by sending it and returning; since the flip a cancel skips `if (x.IsFailure)` and the endpoint goes on.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnEndpointThatSendsTheResultAndReturnsReports()
    {
        await VerifyWithLibrary(Header + """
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

                public async System.Threading.Tasks.Task SentByAHelper()
                {
                    var placed = _orders.Place("x");
                    if ({|FDW072:placed.IsFailure|}) { await SendError(placed.WithoutValue()); return; }

                    _count++;
                }

                private System.Threading.Tasks.Task SendError(Result result) => System.Threading.Tasks.Task.CompletedTask;
            }

            public class Sender
            {
                public System.Threading.Tasks.Task ResultAsync(object answer) => System.Threading.Tasks.Task.CompletedTask;
            }

            public static class ResultHttpStatusMapper
            {
                public static object Answer(Result result, object context) => result;
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7879: a send of something other than x, a send that falls through, and a branch that only reads the reason pass nothing up.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnEndpointBranchThatDoesNotSendTheResultAndReturnIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                private Sender Send { get; } = new Sender();

                public async System.Threading.Tasks.Task SendsSomethingElse()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        await Send.ResultAsync("refused");
                        return;
                    }

                    _count++;
                }

                public async System.Threading.Tasks.Task SendsAndFallsThrough()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        await Send.ResultAsync(ResultHttpStatusMapper.Answer(placed.WithoutValue(), null));
                    }

                    _count++;
                }

                public async System.Threading.Tasks.Task SendsOnlyTheReason()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        await Send.ResultAsync(placed.FailureReason().Message);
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
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AGuardWhoseResultIsAssignedAgainBeforeALaterPassUpReports()
    {
        // FDW-7349: the later pass-ups hand up the results assigned after the guard, not the one it read, so a cancel of the first still goes on.
        await VerifyWithLibrary(Header + """
                public Result<int> Reassigned()
                {
                    var placed = _orders.Place("a");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed;
                    }

                    placed = _orders.Place("b");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed;
                    }

                    placed = _orders.Place("c");
                    return {|FDW072:placed.IsFailure|} ? placed : Result<int>.Succeeded(1);
                }

                public Result<int> AssignedInsideALaterBranch(bool again)
                {
                    var placed = _orders.Place("a");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed;
                    }

                    if (again)
                    {
                        placed = _orders.Place("b");
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AGuardACancelCannotSkipIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> AlreadyNotSuccess()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }

                // A cancel was passed up before the guard, so it never reaches it.
                public Result<int> CancelPassedUpBefore()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return placed;
                    }

                    if (placed.IsFailure)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }

                // The other path passes the result up as well, so a cancel that skips the guard is still passed up.
                public Result<int> CancelPassedUpAfter()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        return placed;
                    }

                    if (placed.IsCancelled)
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }

                public Result<int> BothArmsPassItUp(Fdw.Results.Abstractions.IResultDetails details)
                {
                    var placed = _orders.Place("x");
                    return placed.IsFailure ? placed.WithDetails(details) : placed;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASelectorWhosePickOnlyFeedsALogOrACountIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Logs(IReadOnlyList<Result<int>> all)
                {
                    if (all.Any(r => !r.IsSuccess))
                    {
                        _reasons.Add(all.First(r => r.IsFailure).FailureReason().Message);
                    }

                    return Result<int>.Succeeded(all.Count);
                }

                public Result<int> Counts(IReadOnlyList<Result<int>> all)
                {
                    _count += all.Count(r => r.IsFailure);
                    return Result<int>.Succeeded(_count);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7353: a check on the variable's earlier result says nothing about the result assigned to it later, nor, in a loop, about the one
    // assigned at the end of the pass before.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckAboveAReassignmentDoesNotKeepTheCancelOut()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Reassigned()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                        return placed;

                    placed = _orders.Place("y");
                    if ({|FDW072:placed.IsFailure|})
                        return placed;

                    return Result<int>.Succeeded(1);
                }

                public Result<int> InALoop()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                        return placed;

                    while (_count < 3)
                    {
                        if ({|FDW072:placed.IsFailure|})
                            return placed;

                        _count++;
                        placed = _orders.Place("y");
                    }

                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-8864: on the 2.0 line every result is a union, and this rule must see one. This test failed before the
    // cancel helpers read IsAnyResult and the union producers.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureGuardOfAUnionThatPassesItUpWhileACancelGoesOnReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                public Result<int> Run(IOrderOperations orders)
                {
                    var placed = orders.Count("x");
                    if ({|FDW072:placed.IsFailure|})
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
