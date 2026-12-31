using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW074 (FDW-7824): a new <c>Failure.From(...)</c> built in a branch a cancel of a checked result can reach, read with three
/// states as FDW070 reads the checks. Once a cancel is not a failure (FDW-6067) that branch turns a cancel into a failure. Passing the result up,
/// and a branch behind a check that excludes a cancel, are not reported. The rule ships disabled. Compiled against the real Fdw assemblies, with the
/// callee in an assembly of its own.
/// </summary>
public class CancelRebuiltAsFailureAnalyzerTests : ResultCodeAnalyzerTestBase<CancelRebuiltAsFailureAnalyzer>
{
    private const string Rule = CancelRebuiltAsFailureAnalyzer.DiagnosticId;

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
    public void TheRuleShipsDisabledAsAnError()
    {
        var descriptor = new CancelRebuiltAsFailureAnalyzer().SupportedDiagnostics.Single();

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
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANewFailureACancelOfTheCheckedResultReachesReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> NotSuccess(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return new Result<int>({|FDW074:Failure.From(OrderLog.Refused(logger))|});

                    return placed;
                }

                public Result<int> NotSuccessOrNoValue(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (!placed.HasSucceeded(out var value) || value == 0)
                        return new Result<int>({|FDW074:Failure.From(OrderLog.Missing(logger))|});

                    return placed;
                }

                public Result<int> AfterTheSuccessExit(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        return placed;
                    }

                    return new Result<int>({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                }

                public Result<string> Arm(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    return placed.IsSuccess ? Result<string>.Succeeded("placed") : new Result<string>({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                }

                public Result NonGeneric(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return new Result({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                    }

                    return Result.Succeeded();
                }

                // r316: a local exists whether or not the left of && held, so the fall-through still admits its cancel.
                public Result<int> LocalAfterAShortCircuitExit(ILogger logger, bool wanted)
                {
                    var placed = _orders.Place("x");
                    if (wanted && !placed.IsSuccess && placed.IsFailure)
                        return placed;

                    return new Result<int>({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                }

                // r316: the code's own source alone does not say the caller's token is not what stopped the call.
                public Result<int> OwnStopAlone(ILogger logger, System.Threading.CancellationTokenSource stop)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                        return placed;

                    return stop.IsCancellationRequested ? new Result<int>({|FDW074:Failure.From(OrderLog.Refused(logger))|}) : placed;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultPassedUpOrABranchACancelCannotReachIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> PassedUp()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return placed.PassUp<string>();

                    return Result<string>.Succeeded("placed");
                }

                public Result MadeACause(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return placed.Caused(OrderLog.Refused(logger)).WithoutValue();

                    return Result.Succeeded();
                }

                public Result<int> CancelGuardFirst(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                        return placed;

                    if (!placed.IsSuccess)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    return placed;
                }

                public Result<int> CancelExitFirst(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                        return placed;

                    if (!placed.IsSuccess)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    return placed;
                }

                public Result<int> StatusFailure(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    return placed;
                }

                public Result<int> NoResultChecked(ILogger logger, string name)
                {
                    if (name.Length == 0)
                        return new Result<int>(Failure.From(OrderLog.Missing(logger)));

                    return _orders.Place(name);
                }

                public Result<int> OnlyASuccessReaches(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.HasSucceeded(out var value) && value < 0)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    return placed;
                }

                // r307: FailureCategory answers a category only for a failure, so a true category check excludes a cancel.
                public Result<int> CategoryGated(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return FailureCategory.IsMissing(placed) ? new Result<int>(Failure.From(OrderLog.Missing(logger))) : placed;

                    return placed;
                }

                // r307: `x is { } y` is a null test, not a check of whether x succeeded.
                public Result<int> NullTestOnly(ILogger logger)
                {
                    if (Refusal() is { } refused)
                        return refused;

                    return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                private static Result<int>? Refusal() => null;

                // r316: a call in the right of && runs only when the left holds, so the fall-through holds no cancel of it.
                public Result<int> ShortCircuitCall(ILogger logger, bool wanted)
                {
                    if (wanted && _orders.Place("x") is { IsSuccess: false } refused)
                        return refused;

                    return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                // r316: the code's own source stopped the call and the caller's token did not: the code's own limit, a failure by design.
                public Result<int> OwnTimeLimit(ILogger logger, System.Threading.CancellationTokenSource stop, System.Threading.CancellationToken cancellationToken)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                        return placed;

                    return stop.IsCancellationRequested && !cancellationToken.IsCancellationRequested
                        ? new Result<int>(Failure.From(OrderLog.Refused(logger)))
                        : placed;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7870 part 2: a Chain is called on the result it keeps, so a cancel it is called on stays a cancel (FDW-7830). One called on a new failure, in
    // a branch a cancel of a checked result reaches, is reported where that failure is made.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AChainOfAReceivedResultIsNoNewFailureAndOneOfANewFailureReportsThatFailure()
    {
        await VerifyWithLibrary(Header + """
                public Result NewInner()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return new Result({|FDW074:Failure.From(OrderLog.Refused(null))|}).Chain(null);

                    return Result.Succeeded();
                }

                public Result OverTheReceived()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return placed.Chain(null).WithoutValue();

                    return Result.Succeeded();
                }

                public Result OverItsConversion()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                        return placed.PassUp<string>().Chain(null).WithoutValue();

                    return Result.Succeeded();
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7870 part 1: a helper in the same file that is handed a result a cancel of which reaches the call, and builds a new failure on a path the
    // cancel takes, turns the cancel into a failure: GraphDataSetRunner's RunFailed (02036f3b10) and UiFeedbackStore.Failed<T> (0a5e668292) in their
    // old shapes. Not reported: a helper whose failure no cancel reaches, and a call no cancel reaches.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AHelperThatRebuildsAHandedCancelAsAFailureReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Ran(ILogger logger)
                {
                    var ran = _orders.Place("x");
                    if (ran.IsSuccess)
                        return ran;

                    return {|FDW074:RunFailed(ran, logger)|};
                }

                public Result<int> Changed(ILogger logger)
                {
                    var changed = _orders.Place("x");
                    return changed.IsSuccess ? changed : {|FDW074:Failed<int>(changed, false, logger)|};
                }

                public Result<int> GuardedHelper(ILogger logger)
                {
                    var changed = _orders.Place("x");
                    return changed.IsSuccess ? changed : Guarded<int>(changed, logger);
                }

                public Result<int> OnTheSuccessPath(ILogger logger)
                {
                    var ran = _orders.Place("x");
                    if (!ran.IsSuccess)
                        return ran;

                    return RunFailed(ran, logger);
                }

                private static Result<int> RunFailed(Result<int> ran, ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                private static Result<T> Failed<T>(Result<int> result, bool known, ILogger logger) =>
                    known ? result.PassUp<T>() : new Result<T>(Failure.From(OrderLog.Refused(logger)));

                private static Result<T> Guarded<T>(Result<int> result, ILogger logger) =>
                    !result.IsFailure ? result.PassUp<T>() : new Result<T>(Failure.From(OrderLog.Refused(logger)));
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7870, r332 false positives: a helper's failure behind the code's own stop (GraphDataSetRunner.Outcome's time limit) is not a cancel
    // rebuilt, as CancelReaching reads it; and a Chain over another received result (WorkspacePermissionsOrUndo:70, a failed undo after a cancel)
    // is the code's choice of which result answers, as with a conditional's arms.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheR332FalsePositivesAreNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Ran(System.Threading.CancellationTokenSource stop, System.Threading.CancellationToken cancellationToken, ILogger logger)
                {
                    var ran = _orders.Place("x");
                    return Outcome(ran, stop, cancellationToken, logger);
                }

                public Result<int> Undone(ILogger logger)
                {
                    var created = _orders.Place("x");
                    if (created.IsSuccess)
                        return created;

                    var removed = _orders.Place("undo");
                    if (removed.IsSuccess)
                        return created;

                    return created.IsFailure ? created : removed.Chain(null);
                }

                private static Result<int> Outcome(
                    Result<int> ran, System.Threading.CancellationTokenSource stop, System.Threading.CancellationToken cancellationToken, ILogger logger)
                {
                    if (ran.IsSuccess)
                        return ran;

                    if (stop.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    return ran;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-8864: on the 2.0 line every result is a union, and this rule must see one. This test failed before the
    // cancel helpers read IsAnyResult and the union producers.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANewUnionFailureACancelOfTheCheckedUnionReachesReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                public Result<int> Run(ILogger logger, IOrderOperations orders)
                {
                    var placed = orders.Count("x");
                    if (!placed.IsSuccess)
                    {
                        return new Result<int>({|FDW074:Failure.From(OrderLog.Refused(logger))|});
                    }

                    return placed;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
