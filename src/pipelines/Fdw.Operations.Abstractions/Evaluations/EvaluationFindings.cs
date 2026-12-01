using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// What the evaluations of an <c>Evaluate</c> came to, without a value (FDW-7477): the answer of a component's, and what a failed <c>Evaluate</c> carries on its
/// failure (<see cref="EvaluatedFailures.FindingsOf"/>).
/// </summary>
/// <param name="Fired">The rules that were not met and so fired, each with what its result policy came to.</param>
/// <param name="NotMeasured">The rules that were not judged because a value they name was not reported.</param>
/// <param name="NotJudged">The figures that could not be judged; when this is not empty, an empty <paramref name="Fired"/> does not say every evaluation was met.</param>
public sealed record EvaluationFindings(
    IReadOnlyList<EvaluationFired> Fired, IReadOnlyList<EvaluationNotMeasured> NotMeasured, IReadOnlyList<EvaluationNotJudged> NotJudged);
