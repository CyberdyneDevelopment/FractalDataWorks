using System;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// Tests for the answer of a pipeline's <c>Evaluate</c> (FDW-7475): which case a run becomes, what the case holds, and what <c>Execute</c> would have answered.
/// </summary>
public sealed class EvaluatedTests
{
    private static readonly EvaluationFindings NothingFired = new([], [], [new EvaluationNotJudged("load/sink", "the store did not answer")]);

    private static readonly EvaluationFindings OneFired = new(
        [new EvaluationFired("watch", 1, Guid.Parse("77777777-7777-4777-8777-777777777771"), "page", "Notify", "rows below 5", Result.Succeeded())], [], []);

    // Why no default arm: the strict build fails on CS8509 unless the compiler sees every case of the union from this assembly.
    private static string CaseOf(Evaluated<int> answer) => answer switch
    {
        Met<int> => "met",
        Unmet<int> => "not met",
        Failure => "failed",
        Cancelled => "cancelled",
    };

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ARunWhoseRulesAreMetHasItsValueAndWhatWasNotJudged()
    {
        var answer = Evaluated<int>.Of(Result<int>.Succeeded(3), NothingFired);

        CaseOf(answer).ShouldBe("met");
        (answer is Met<int> met ? (met.Value, met.NotJudged.Count) : (0, 0)).ShouldBe((3, 1));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ARunWithAnUnmetRuleHasItsValueAndIsNotAnError()
    {
        var answer = Evaluated<int>.Of(Result<int>.Succeeded(3), OneFired);

        CaseOf(answer).ShouldBe("not met");
        (answer is Unmet<int> unmet ? (unmet.Value, unmet.Fired.Count) : (0, 0)).ShouldBe((3, 1));
        answer.ToResult().HasSucceeded(out var value).ShouldBeTrue();
        value.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void AFailedRunCarriesItsFindings()
    {
        var answer = Evaluated<int>.Of(Failure.From(MissingValue.Message("Int32")), OneFired);

        CaseOf(answer).ShouldBe("failed");
        EvaluatedFailures.FindingsOf(answer.ToResult().WithoutValue()).ShouldBeSameAs(OneFired);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ACancelledRunCarriesItsFindingsAndStaysCancelled()
    {
        var answer = Evaluated<int>.Of(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>(), OneFired);

        CaseOf(answer).ShouldBe("cancelled");
        EvaluatedFailures.FindingsOf(answer.ToResult().WithoutValue()).ShouldBeSameAs(OneFired);
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Etl")]
    public void ARunThatAnsweredNoValueIsAFailure()
    {
        CaseOf(Evaluated<int>.Of(Result<int>.NoValue(), NothingFired)).ShouldBe("failed");
    }
}
