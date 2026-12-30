using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW075 (FDW-7885), FDW074's mirror: a received cancel answered as a success, or let down the success path. Reported: a <c>Success</c> a cancel of
/// a checked result can reach (the arm of <c>x.IsFailure ? Failure(..) : Success()</c>, a <c>return Success()</c> after an exit a cancel skips), and an
/// exit a cancel skips with code after it that a cancel reaches. Not reported: a success behind a check that excludes a cancel, an exit behind
/// <c>IsFailure</c> that passes x up (FDW072's), a call in the right of <c>&amp;&amp;</c>, the code's own stop, a null test, an exit followed only by
/// code a later check protects, an exit with nothing after it, and a cancel's path stated with <c>IsCancelled</c>. The rule ships disabled.
/// </summary>
public class CancelTakenAsSuccessAnalyzerTests : ResultCodeAnalyzerTestBase<CancelTakenAsSuccessAnalyzer>
{
    private const string Rule = CancelTakenAsSuccessAnalyzer.DiagnosticId;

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
    public void TheRuleShipsDisabledAsAnError()
    {
        var descriptor = new CancelTakenAsSuccessAnalyzer().SupportedDiagnostics.Single();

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
                public Result<string> Arm(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    return placed.IsFailure ? new Result<string>(Failure.From(OrderLog.Refused(logger))) : {|FDW075:Result<string>.Succeeded("placed")|};
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessACancelOfTheCheckedResultReachesReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> Arm(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    return placed.IsFailure ? new Result<string>(Failure.From(OrderLog.Refused(logger))) : {|FDW075:Result<string>.Succeeded("placed")|};
                }

                public Result AfterTheExit(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        return new Result(Failure.From(OrderLog.Refused(logger)));
                    }

                    return {|FDW075:Result.Succeeded()|};
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // The r320 sites fdw-7541-worker fixed by hand, in their shape before the fix (FlowSend, RunGrants.Revoke, PipelineOffers.Retire,
    // PipelineDisableRecord; FlowLoadDestination).
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheR320SitesInTheirShapeBeforeTheFixReport()
    {
        await VerifyWithLibrary(Header + """
                public Result Sent(ILogger logger)
                {
                    var sent = _orders.Place("x");
                    return sent.IsFailure ? new Result(Failure.From(OrderLog.Refused(logger))) : {|FDW075:Result.Succeeded()|};
                }

                public Result<int> Loaded(bool staged)
                {
                    var loaded = _orders.Place("x");
                    return loaded.IsFailure || !staged ? loaded : {|FDW075:Sweep()|};
                }

                private Result<int> Sweep() => _orders.Place("sweep");
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnExitACancelSkipsReports()
    {
        await VerifyWithLibrary(Header + """
                public void ActsAfterTheExit(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if ({|FDW075:placed.IsFailure|})
                    {
                        OrderLog.Refused(logger);
                        return;
                    }

                    _count++;
                }

                public Result<int> ActsBeforePassingUp(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if ({|FDW075:placed.IsFailure|})
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    _count++;
                    return placed;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessOrAnExitACancelCannotGoOnFromIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> BehindASuccessCheck()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                        return Result<string>.Succeeded("placed");

                    return placed.PassUp<string>();
                }

                // A success takes this exit, so the code after it is the failure path: FDW074's, not FDW075's.
                public Result<int> AnExitASuccessTakes()
                {
                    var placed = _orders.Place("x");
                    if (placed.HasSucceeded(out var value))
                        return Result<int>.Succeeded(value);

                    _count++;
                    return placed;
                }

                // FDW072 reports this guard: the exit passes the result up behind IsFailure.
                public Result<int> PassedUpBehindIsFailure()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                        return placed;

                    _count++;
                    return placed;
                }

                public void ALaterCheckProtects(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        OrderLog.Refused(logger);
                        return;
                    }

                    if (!placed.IsSuccess)
                        return;

                    _count++;
                }

                public void NothingAfterTheExit(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        OrderLog.Refused(logger);
                        return;
                    }
                }

                public void TheCancelsPathIsStated(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure || placed.IsCancelled)
                    {
                        OrderLog.Refused(logger);
                        return;
                    }

                    _count++;
                }

                // FDW-7831 lessons: a call in the right of && does not exist where the left is false, the code's own stop is deliberate, a null test is not a check.
                public Result ShortCircuitCall(bool wanted)
                {
                    if (wanted && _orders.Place("x") is { IsSuccess: false } refused)
                        return refused.WithoutValue();

                    return Result.Succeeded();
                }

                public Result<int> OwnStop(System.Threading.CancellationTokenSource stop, System.Threading.CancellationToken cancellationToken)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                        return placed;

                    return stop.IsCancellationRequested && !cancellationToken.IsCancellationRequested ? Result<int>.Succeeded(0) : placed;
                }

                public Result<int> NullTestOnly()
                {
                    if (Refusal() is { } refused)
                        return refused;

                    return Result<int>.Succeeded(1);
                }

                private static Result<int>? Refusal() => null;

                // r320 FlowLoadDestination after its fix, and FDW072's pure guard.
                public Result<int> LoadedFixed(bool staged)
                {
                    var loaded = _orders.Place("x");
                    return !loaded.IsSuccess || !staged ? loaded : Sweep();
                }

                public Result<int> PureFailureGuard()
                {
                    var loaded = _orders.Place("x");
                    return loaded.IsFailure ? loaded : Sweep();
                }

                // r320 FlowSequence after its fix: the other arm passes up another result the condition checks, which is the code's choice.
                public Result<int> Sequenced()
                {
                    var run = _orders.Place("x");
                    var ended = _orders.Place("y");
                    return !run.IsSuccess || ended.IsSuccess ? run : ended;
                }

                private Result<int> Sweep() => _orders.Place("sweep");
            }
            """, ResultCodeSources.Library, Rule);
    }

    // r322 false positives, now read right: a member that returns its argument's codes passes a cancel up; and an
    // endpoint's send of x then return behind IsFailure is FDW072's (FDW-7879), not FDW075's too.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheR322FalsePositivesAreNotReported()
    {
        await VerifyWithLibrary(Header + """
                private Sender Send { get; } = new Sender();

                public Result<int> HandedToAReturner()
                {
                    var placed = _orders.Place("x");
                    return placed.IsSuccess ? placed : Raised<int>(placed);
                }

                public async System.Threading.Tasks.Task SentAndReturned()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        await Send.ResultAsync(placed);
                        return;
                    }

                    _count++;
                }

                [ReturnsCodesOfArgument(nameof(failure))]
                private static Result<T> Raised<T>(Result<int> failure) => failure.PassUp<T>();
            }

            public class Sender
            {
                public System.Threading.Tasks.Task ResultAsync(object answer) => System.Threading.Tasks.Task.CompletedTask;
            }
            """, ResultCodeSources.Library, Rule);
    }

    // Shape 4 (fdw-7542, TdsRequestEnd:31): after an exit a success takes and an exit only a failure takes, the code left is reached by a cancel alone.
    // It is the cancel's own answer, not a success path a cancel slips down.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task CodeOnlyACancelReachesIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public void End()
                {
                    var outcome = _orders.Place("x");
                    if (outcome.IsSuccess)
                    {
                        _count++;
                        return;
                    }

                    if (outcome.IsFailure)
                    {
                        _count--;
                        return;
                    }

                    _count = 0;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // Shapes 3 and 2 (fdw-7542, UiFeedbackStore:327, :346, :367): an arm that hands x on to a call is read as `if (!x.IsSuccess) return Call(x);`,
    // which FDW075 leaves alone: what the callee does with a cancel is the callee's to answer (FDW-7870's helper gap). An arm that does not hand x
    // on still reports (the r320 sweep).
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnArmThatHandsTheResultOnIsReadAsTheIfForm()
    {
        await VerifyWithLibrary(Header + """
                public async System.Threading.Tasks.Task<Result> Pictured()
                {
                    var pictured = _orders.Place("x");
                    return pictured.IsSuccess ? pictured.WithoutValue() : await Undo(pictured);
                }

                public async System.Threading.Tasks.Task<Result> Tagged()
                {
                    var tagged = _orders.Place("x");
                    if (!tagged.IsSuccess)
                        return await Undo(tagged);

                    return tagged.WithoutValue();
                }

                public Result<int> Changed()
                {
                    var changed = _orders.Place("x");
                    return changed.IsSuccess ? changed : Failed<int>(changed, "change");
                }

                public Result<int> Swept()
                {
                    var loaded = _orders.Place("x");
                    return loaded.IsFailure || _count > 0 ? loaded : {|FDW075:Sweep()|};
                }

                private System.Threading.Tasks.Task<Result> Undo(Result<int> cause) => System.Threading.Tasks.Task.FromResult(cause.WithoutValue());

                private static Result<T> Failed<T>(Result<int> result, string action) => result.PassUp<T>();

                private Result<int> Sweep() => _orders.Place("y");
            }
            """, ResultCodeSources.Library, Rule);
    }

    // Shape 1 (fdw-7542, 10 workspace sites): a bool predicate in source is read by its body, its parameter standing for the argument. IsRefusal is
    // `IsFailure && ..`, so it is true for a failure only; Hides checks `IsFailure` too. A predicate whose body does not exclude a
    // cancel is read as nothing, and the Success behind it still reports: no default.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task APredicateIsReadByItsBody()
    {
        await VerifyWithLibrary(Header + """
                public Result<bool> Listed()
                {
                    var views = _orders.Place("x");
                    return views.IsSuccess || Refusals.IsRefusal(views) ? Result<bool>.Succeeded(views.IsSuccess) : views.PassUp<bool>();
                }

                public Result<bool> Selected()
                {
                    var write = _orders.Place("x");
                    if (!write.IsSuccess && !Refusals.IsRefusal(write))
                        return write.PassUp<bool>();

                    return Result<bool>.Succeeded(write.IsSuccess);
                }

                public Result<int?> Hidden()
                {
                    var permitted = _orders.Place("x");
                    if (!permitted.HasSucceeded(out var value))
                    {
                        return Refusals.Hides(permitted) ? Result<int?>.Succeeded(null) : permitted.PassUp<int?>();
                    }

                    return Result<int?>.Succeeded(value);
                }

                public Result<int?> Unread()
                {
                    var permitted = _orders.Place("x");
                    if (!permitted.HasSucceeded(out var value))
                    {
                        return Refusals.Unknown(permitted) ? {|FDW075:Result<int?>.Succeeded(null)|} : permitted.PassUp<int?>();
                    }

                    return Result<int?>.Succeeded(value);
                }
            }

            public static class Refusals
            {
                public static bool IsRefusal(Result<int> result) => result.IsFailure && !IsUndetermined(result);

                public static bool IsUndetermined(Result<int> failure) => failure.CurrentMessage is null;

                public static bool Hides(Result<int> refusal)
                {
                    return refusal.IsFailure && refusal.CurrentMessage is not null;
                }

                public static bool Unknown(Result<int> result) => result.CurrentMessage is not null;
            }
            """, ResultCodeSources.Library, Rule);
    }

    // Shape 5 (fdw-7541, OrchestrationExecutor:745): inside `if (!r.IsSuccess)`, a failure is thrown and what is left is a cancel's own answer, the
    // throw of OperationCanceledException. The same reading as shape 4: no success reaches it.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACancelThrownAsACancelInsideTheNonSuccessBlockIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public int Run(System.Threading.CancellationToken cancellationToken)
                {
                    var result = _orders.Place("x");
                    if (!result.IsSuccess)
                    {
                        if (result.IsFailure)
                        {
                            throw new System.InvalidOperationException("failed");
                        }

                        throw new System.OperationCanceledException(cancellationToken);
                    }

                    return result.HasSucceeded(out var value) ? value : throw new System.InvalidOperationException("no value");
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // Shape 8 (FDW-7895, HomePageChange.Recorded): the result of a method that states [AnswersNoCancel], held in a local never assigned again, is a
    // success or a failure only, so an exit behind IsFailure leaves no cancel to slip on. A method without the declaration is still read as able to
    // answer a cancel, and so is a local assigned again.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultStatedToAnswerNoCancelIsReadWithoutOne()
    {
        await VerifyWithLibrary(Header + """
                public async System.Threading.Tasks.Task<Result<int>> Recorded(ILogger logger)
                {
                    var audited = await Audits.Committed().ConfigureAwait(false);
                    if (audited.IsFailure)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    _count++;
                    return Result<int>.Succeeded(_count);
                }

                public async System.Threading.Tasks.Task<Result<int>> Unstated(ILogger logger)
                {
                    var audited = await Audits.Unstated().ConfigureAwait(false);
                    if ({|FDW075:audited.IsFailure|})
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    _count++;
                    return {|FDW075:Result<int>.Succeeded(_count)|};
                }

                public async System.Threading.Tasks.Task<Result<int>> AssignedAgain(ILogger logger)
                {
                    var audited = await Audits.Committed().ConfigureAwait(false);
                    audited = await Audits.Unstated().ConfigureAwait(false);
                    if ({|FDW075:audited.IsFailure|})
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    _count++;
                    return {|FDW075:Result<int>.Succeeded(_count)|};
                }
            }

            public static class Audits
            {
                [AnswersNoCancel]
                public static System.Threading.Tasks.Task<Result> Committed() => System.Threading.Tasks.Task.FromResult<Result>(Result.Succeeded());

                public static System.Threading.Tasks.Task<Result> Unstated() => System.Threading.Tasks.Task.FromResult<Result>(Result.Succeeded());
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7353: a check on the variable's earlier result says nothing about the result assigned to it later.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckAboveAReassignmentDoesNotKeepTheCancelOut()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Reassigned(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                        return placed;

                    placed = _orders.Place("y");
                    if (placed.IsFailure)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    return {|FDW075:Result<int>.Succeeded(1)|};
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7353, r329 (SqlServerCatalogImporter:103): every assignment is followed at once by its own guard, one of them inside a block that may be
    // skipped. On each path the guard after the latest assignment is what holds, so no cancel reaches the Success. With the guard inside the
    // block removed, the path through the block carries an unchecked result to the Success.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReassignmentFollowedByItsOwnGuardIsCredited()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Imported(bool skip)
                {
                    var added = _orders.Place("t");
                    if (!added.IsSuccess)
                        return added;

                    added = _orders.Place("v");
                    if (!added.IsSuccess)
                        return added;

                    if (!skip)
                    {
                        added = _orders.Place("p");
                        if (!added.IsSuccess)
                            return added;

                        _count++;
                    }

                    return Result<int>.Succeeded(_count);
                }

                public Result<int> GuardMissing(bool skip)
                {
                    var added = _orders.Place("t");
                    if (!added.IsSuccess)
                        return added;

                    added = _orders.Place("v");
                    if (!added.IsSuccess)
                        return added;

                    if (!skip)
                    {
                        added = _orders.Place("p");
                        _count++;
                    }

                    return {|FDW075:Result<int>.Succeeded(_count)|};
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7870 part 3, FlowExecutor:152 before 9800737522: an if with no else and no exit, true for a failure only, whose body is the only thing done
    // with the result (it hands it on through Caused). A cancel skips it and the code goes on as if the result succeeded. Not reported: a check a
    // cancel takes too, a body that only counts or logs, and code after the if that deals with the result.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOnlyActACancelSkipsReports()
    {
        await VerifyWithLibrary(Header + """
                public void Stopped(System.Collections.Generic.List<Result> stops, ILogger logger)
                {
                    var result = _orders.Place("x");
                    if ({|FDW075:result.IsFailure|})
                    {
                        stops.Add(result.Caused(OrderLog.Refused(logger)).WithoutValue());
                    }

                    _count++;
                }

                public void StoppedByStatus(System.Collections.Generic.List<Result> stops, ILogger logger)
                {
                    var result = _orders.Place("x");
                    if ({|FDW075:result.IsFailure|})
                        stops.Add(result.Caused(OrderLog.Refused(logger)).WithoutValue());
                }

                public void StoppedOnAnyNonSuccess(System.Collections.Generic.List<Result> stops, ILogger logger)
                {
                    var result = _orders.Place("x");
                    if (!result.IsSuccess)
                        stops.Add(result.Caused(OrderLog.Refused(logger)).WithoutValue());
                }

                public void OnlyCounted()
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        _count++;
                }

                public Result PassedUpAfter(System.Collections.Generic.List<Result> stops, ILogger logger)
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        stops.Add(result.Caused(OrderLog.Refused(logger)).WithoutValue());

                    return result.WithoutValue();
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7870 part 1: a helper in the same file that answers a handed cancel with a success is reported at the call; one that returns the result it
    // is handed passes the cancel up, so the call counts as a pass-up and the exit before it is not reported.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AHelperIsReadByItsBody()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Answered()
                {
                    var read = _orders.Place("x");
                    if (read.IsSuccess)
                        return read;

                    return {|FDW075:Empty(read)|};
                }

                public Result<int> Handed(ILogger logger)
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));

                    return Passed(placed);
                }

                private static Result<int> Empty(Result<int> read) => Result<int>.Succeeded(0);

                private static Result<int> Passed(Result<int> placed) => placed;
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7870, r332 false positives: a result made right there in the argument list (GraphPayloadReader:300, `Noted(problems, GraphRefusal.Of(..))`)
    // is not a received result; and a helper whose success carries the parameter in its value (AuthenticationFlowAdministration's Shown, the gate's
    // state) reports on it rather than dropping it, so what a cancel becomes is decided inside the callee.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheR332FalsePositivesAreNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Made(System.Collections.Generic.List<string> problems)
                {
                    return Noted(problems, _orders.Place("x"));
                }

                public Result<string> Shown()
                {
                    var gate = _orders.Place("gate");
                    return State(gate);
                }

                private static Result<int> Noted(System.Collections.Generic.List<string> problems, Result<int> refusal)
                {
                    if (problems is null)
                        return refusal;

                    problems.Add("refused");
                    return Result<int>.Succeeded(0);
                }

                private static Result<string> State(Result<int> gate) => Result<string>.Succeeded(Describe(gate));

                private static string Describe(Result<int> gate) => gate.IsSuccess ? "gated" : "not gated";
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-7870 (the coordinator's yes, recorded on the item): a local assigned once from a call handed at least one CancellationToken, all of them
    // CancellationToken.None or default, and no result, answers no cancel: a cancel is returned only for the caller's own token (FDW-6051, FDW-6064),
    // and None cannot be cancelled. The Undo shape of OrganizationFounding and TenantFounding. The same on the caller's token, or with None but a
    // result handed in, still reports.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultOfACallThatRanOnNoneAnswersNoCancel()
    {
        await VerifyWithLibrary(Header + """
                public void Undone(System.Collections.Generic.List<Result> notUndone, ILogger logger)
                {
                    var removed = Remove(1, System.Threading.CancellationToken.None);
                    if (removed.IsFailure)
                        notUndone.Add(removed.Caused(OrderLog.Refused(logger)));
                }

                public void UndoneOnDefault(System.Collections.Generic.List<Result> notUndone, ILogger logger)
                {
                    var removed = Remove(1, default);
                    if (removed.IsFailure)
                        notUndone.Add(removed.Caused(OrderLog.Refused(logger)));
                }

                public void UndoneOnTheCallersToken(System.Collections.Generic.List<Result> notUndone, ILogger logger, System.Threading.CancellationToken cancellationToken)
                {
                    var removed = Remove(1, cancellationToken);
                    if ({|FDW075:removed.IsFailure|})
                        notUndone.Add(removed.Caused(OrderLog.Refused(logger)));
                }

                public void UndoneWithAResultHandedIn(System.Collections.Generic.List<Result> notUndone, ILogger logger)
                {
                    var held = _orders.Place("x");
                    var removed = Pass(held, System.Threading.CancellationToken.None);
                    if ({|FDW075:removed.IsFailure|})
                        notUndone.Add(removed.Caused(OrderLog.Refused(logger)));
                }

                // FDW-8864, r741 (FlowLoadDestination.Run): another block of the member declares a local of the same name on the caller's token; the
                // one read here is the one in scope, which ran on None.
                public void UndoneInTwoBlocks(System.Collections.Generic.List<Result> notUndone, ILogger logger, System.Threading.CancellationToken cancellationToken, bool first)
                {
                    if (first)
                    {
                        var removed = Remove(1, cancellationToken);
                        if (!removed.IsSuccess)
                            notUndone.Add(removed);
                    }

                    if (_count > 0)
                    {
                        var removed = Remove(2, System.Threading.CancellationToken.None);
                        if (removed.IsFailure)
                            notUndone.Add(removed.Caused(OrderLog.Refused(logger)));
                    }
                }

                // FDW-8864, r746 (ApiEndpointRegistration.ReadEndpoint): the same call waited for with GetAwaiter().GetResult().
                public void UndoneWithABlockingWait(System.Collections.Generic.List<Result> notUndone, ILogger logger)
                {
                    var removed = RemoveLater(1, System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                    if (removed.IsFailure)
                        notUndone.Add(removed.Caused(OrderLog.Refused(logger)));
                }

                private static Result Remove(int id, System.Threading.CancellationToken cancellationToken) => Result.Succeeded();

                private static System.Threading.Tasks.Task<Result> RemoveLater(int id, System.Threading.CancellationToken cancellationToken) =>
                    System.Threading.Tasks.Task.FromResult<Result>(Result.Succeeded());

                private static Result Pass(Result<int> held, System.Threading.CancellationToken cancellationToken) => held.WithoutValue();
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-8864: on the 2.0 line every result is a union, and this rule must see one. This test failed before the
    // cancel helpers read IsAnyResult (r737), and after it until this rule's name test took Result<T>.Succeeded (r738).
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionSuccessACancelOfTheCheckedUnionReachesReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                public Result<string> Arm(ILogger logger, IOrderOperations orders)
                {
                    var placed = orders.Count("x");
                    return placed.IsFailure ? new Result<string>(Failure.From(OrderLog.Refused(logger))) : {|FDW075:Result<string>.Succeeded("placed")|};
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACancelThrownAfterAFailureExitInsideANotSucceededBranchOfAUnionIsNotReported()
    {
        // FDW-8864, r739: OrchestrationExecutor.ExecuteWithStepExecutor. A union whose value can hold null answers HasSucceeded false only for a
        // failure or a cancel, so after the failure exit only the cancel is left, and it is thrown as one.
        await VerifyWithLibrary("""
            using System;
            using System.Threading;
            using Fdw.Results;
            using Orders;

            public class Service
            {
                public string? Run(IOrderOperations orders, CancellationToken cancellationToken)
                {
                    var labelled = orders.Label("x");
                    if (!labelled.HasSucceeded(out var label))
                    {
                        if (labelled.IsFailure)
                        {
                            throw new InvalidOperationException(labelled.FailureReason().Message);
                        }

                        throw new OperationCanceledException(labelled.CurrentMessage, cancellationToken);
                    }

                    return label;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureExitFollowedByANotSucceededExitOfAUnionIsNotReported()
    {
        // FDW-8864, r743: StreamRecordsEndpointBase. The failure exit is followed by `if (!x.HasSucceeded(out var v)) return;`, which is where the
        // cancel leaves; HasSucceeded is a check of x, so the walk passes it and what follows is reached by a success only.
        await VerifyWithLibrary("""
            using System.Collections.Generic;
            using Fdw.Results;
            using Orders;

            public class Service
            {
                public void Write(IOrderOperations orders, List<string> written, List<string> failures)
                {
                    var labelled = orders.Label("x");
                    if (labelled.IsFailure)
                    {
                        failures.Add(labelled.FailureReason().Message);
                        return;
                    }

                    if (!labelled.HasSucceeded(out var label))
                        return;

                    written.Add(label!);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
