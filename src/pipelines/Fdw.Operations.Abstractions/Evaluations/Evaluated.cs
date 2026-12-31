using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// What an <c>Evaluate</c> with no value of its own answers, such as a component's (FDW-7477, FDW-7475): every rule met, a rule not met, a failure or a
/// cancel. The compiler checks that a switch over it handles all four.
/// </summary>
/// <remarks>
/// "we can do Evaluate and get back a TResult, a TCondition or a TError" (2026-11-23). An unmet rule is the condition; only <see cref="Failure"/> is an
/// error. A failure carries what the evaluations came to in its details (<see cref="EvaluatedFailures.FindingsOf"/>).
/// </remarks>
public union Evaluated(Met, Unmet, Failure, Cancelled)
{
    /// <summary>Makes the answer of a run from how it ended and what its evaluations came to.</summary>
    /// <param name="ran">How the run ended.</param>
    /// <param name="findings">What its evaluations came to.</param>
    /// <returns>
    /// For a run that succeeded, <see cref="Unmet"/> when a rule fired and <see cref="Met"/> when none did; otherwise the run's failure or cancel with the
    /// findings in its details.
    /// </returns>
    public static Evaluated Of(Result ran, EvaluationFindings findings) => ran switch
    {
        Success when findings.Fired.Count > 0 => new Unmet(findings.Fired, findings.NotMeasured, findings.NotJudged),
        Success => new Met(findings.NotMeasured, findings.NotJudged),
        Failure failure => EvaluatedFailures.Carrying(failure, findings),
        Cancelled cancelled => EvaluatedFailures.Carrying(cancelled, findings),
    };

    /// <summary>Gives the run's own answer, without what its evaluations came to: where a caller reports only whether the run succeeded.</summary>
    /// <returns>A success for <see cref="Met"/> and for <see cref="Unmet"/>, because an unmet rule is not an error; the failure or the cancel as it is.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result ToResult() => this switch
    {
        Met => Result.Succeeded(),
        Unmet => Result.Succeeded(),
        Failure failure => failure,
        Cancelled cancelled => cancelled,
    };
}

/// <summary>
/// What an <c>Evaluate</c> answers (FDW-7477, FDW-7475): every rule met, a rule not met, a failure or a cancel. The compiler checks that a switch over it
/// handles all four.
/// </summary>
/// <remarks>
/// Both <see cref="Met{TValue}"/> and <see cref="Unmet{TValue}"/> have the run's value. An unmet rule is a condition and not an error; a run that fails
/// answers its failure, as <c>Execute</c> does, with what its evaluations came to in the details (<see cref="EvaluatedFailures.FindingsOf"/>).
/// <typeparamref name="TValue"/> is what the run answers with. It has no <c>typeparam</c> tag, because RCS1263 does not find a union's type parameter. It
/// cannot be a nullable type: a run that succeeded has its value, and a run that answered none is a failure (<see cref="Of"/>).
/// </remarks>
public union Evaluated<TValue>(Met<TValue>, Unmet<TValue>, Failure, Cancelled)
    where TValue : notnull
{
    /// <summary>Makes the answer of a run from how it ended and what its evaluations came to.</summary>
    /// <param name="ran">What the run answered.</param>
    /// <param name="findings">What its evaluations came to.</param>
    /// <returns>
    /// For a run that succeeded, <see cref="Unmet{TValue}"/> when a rule fired and <see cref="Met{TValue}"/> when none did; otherwise the run's failure or
    /// cancel with the findings in its details. A run that answered no value is a failure that says so.
    /// </returns>
    public static Evaluated<TValue> Of(Result<TValue> ran, EvaluationFindings findings) => ran switch
    {
        Success<TValue> unmet when findings.Fired.Count > 0 => new Unmet<TValue>(unmet.Value, findings.Fired, findings.NotMeasured, findings.NotJudged),
        Success<TValue> met => new Met<TValue>(met.Value, findings.NotMeasured, findings.NotJudged),
        None => EvaluatedFailures.Carrying(Failure.From(ran.NoValueReason()), findings),
        Failure failure => EvaluatedFailures.Carrying(failure, findings),
        Cancelled cancelled => EvaluatedFailures.Carrying(cancelled, findings),
    };

    /// <summary>Gives what <c>Execute</c> would have answered, without what the evaluations came to.</summary>
    /// <returns>The run's value for <see cref="Met{TValue}"/> and for <see cref="Unmet{TValue}"/>, because an unmet rule is not an error; the failure or the cancel as it is.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<TValue> ToResult() => this switch
    {
        Met<TValue> met => Result<TValue>.Succeeded(met.Value),
        Unmet<TValue> unmet => Result<TValue>.Succeeded(unmet.Value),
        Failure failure => failure,
        Cancelled cancelled => cancelled,
    };
}
