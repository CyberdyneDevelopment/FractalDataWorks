using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW076 (FDW-7915): a member that states <c>[AnswersNoCancel]</c> must not be able to return a caller's cancel. It hands no token it received on,
/// and every result it returns is a Success or a Failure, the result of a member that states <c>[AnswersNoCancel]</c>, or the result of a call that ran
/// on CancellationToken.None with no result handed in (the reading ResultStateGuards.AnswersNoCancel has, FDW-7870), or a PassUp of one of those.
/// The rule ships disabled.
/// </summary>
public class AnswersNoCancelUnprovenAnalyzerTests : ResultCodeAnalyzerTestBase<AnswersNoCancelUnprovenAnalyzer>
{
    private const string Rule = AnswersNoCancelUnprovenAnalyzer.DiagnosticId;

    private const string Header = """
        using System.Threading;
        using System.Threading.Tasks;
        using Fdw.Results;
        using Orders;

        public interface IAudit
        {
            Task<Result> Record(string entry, CancellationToken cancellationToken);
        }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public void TheRuleShipsDisabledAsAnError()
    {
        var descriptor = new AnswersNoCancelUnprovenAnalyzer().SupportedDiagnostics.Single();

        Assert.Equal(Rule, descriptor.Id);
        Assert.False(descriptor.IsEnabledByDefault);
        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
    }

    // The 13 declarations of FDW-7895 are these shapes: RecordCommitted runs its record on None, and each audit helper returns only its result.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMemberThatCanVouchForEveryReturnIsNotReported()
    {
        await VerifyWithLibrary(Header + """
            public static class Audits
            {
                [AnswersNoCancel]
                public static Task<Result> RecordCommitted(this IAudit audit, string entry) => audit.Record(entry, CancellationToken.None);

                [AnswersNoCancel]
                public static Task<Result> RecordRole(IAudit audit, string role) => audit.RecordCommitted("role " + role);

                [AnswersNoCancel]
                public static Result Decided(bool ok) => ok ? Result.Succeeded() : new Result(Failure.From(OrderLog.Refused(null)));

                [AnswersNoCancel]
                public static Task<Result> Nothing() => Task.FromResult(Result.Succeeded());

                [AnswersNoCancel]
                public static Result<int> Converted(bool ok) => Decided(ok).PassUp<int>();

                [AnswersNoCancel]
                public static async Task<Result> Awaited(IAudit audit)
                {
                    var recorded = await audit.Record("x", default).ConfigureAwait(false);
                    if (!recorded.IsSuccess)
                        return recorded;

                    return Result.Succeeded();
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMemberThatCanReturnACancelIsReported()
    {
        await VerifyWithLibrary(Header + """
            public static class Unproven
            {
                [AnswersNoCancel]
                public static async Task<Result> PassesItsToken(IAudit audit, CancellationToken cancellationToken)
                {
                    await audit.Record("x", {|FDW076:cancellationToken|}).ConfigureAwait(false);
                    return Result.Succeeded();
                }

                [AnswersNoCancel]
                public static Result ReturnsItsParameter(Result received) => {|FDW076:received|};

                [AnswersNoCancel]
                public static Result<int> ReturnsAnUnstatedCall(IOrderService orders) => {|FDW076:orders.Place("x")|};

                [AnswersNoCancel]
                public static Result ReturnsACancel() => new Result({|FDW076:Cancelled.From(new Fdw.Messages.GenericMessage("stopped"))|});
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-8212: after the sweep a new result is the union's. Result.Succeeded, Result<T>.Succeeded and NoValue are new successes and Failure.From a new
    // failure; PassUp and WithoutValue keep what they convert. A cancel the member makes is still reported.
    // Why each member returns the union or the case itself: the tests compile with the pinned Roslyn 5.3.0, which makes no conversion from a case to a
    // union (r635, r636).
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheUnionsNewResultsAreVouchedForAndTheirCancelIsNot()
    {
        await VerifyWithLibrary(Header + """
            public static class UnionAudits
            {
                [AnswersNoCancel]
                public static Task<Result> Nothing() => Task.FromResult(Result.Succeeded());

                [AnswersNoCancel]
                public static Result<int> Counted(bool ok) => ok ? Result<int>.Succeeded(1) : Result<int>.NoValue();

                [AnswersNoCancel]
                public static Failure Refused() => Failure.From(OrderLog.Refused(null));

                [AnswersNoCancel]
                public static Result<string> Passed(bool ok) => Counted(ok).PassUp<string>();

                [AnswersNoCancel]
                public static Result Plain(bool ok) => Counted(ok).WithoutValue();

                [AnswersNoCancel]
                public static Cancelled Stopped() => {|FDW076:Cancelled.From(new Fdw.Messages.GenericMessage("stopped"))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-8864: on the 2.0 line every result is a union, and this rule must see one. This test failed before the
    // cancel helpers read IsAnyResult and the union producers.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMemberAnsweringAUnionThatCanReturnACancelIsReported()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public static class Unproven
            {
                [AnswersNoCancel]
                public static Result<int> ReturnsAnUnstatedCall(IOrderOperations orders) => {|FDW076:orders.Count("x")|};

                [AnswersNoCancel]
                public static Result<int> ReturnsItsParameter(Result<int> received) => {|FDW076:received|};
            }
            """, ResultCodeSources.Library, Rule);
    }
}
