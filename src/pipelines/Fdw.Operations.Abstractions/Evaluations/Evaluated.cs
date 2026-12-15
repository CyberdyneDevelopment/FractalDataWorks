using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// What an <c>Evaluate</c> answers when the run succeeded (FDW-7477): the run's value, and what its evaluations came to while it ran. An unmet evaluation is a
/// condition, not an error; a run that fails answers its failure instead, as <c>Execute</c> does.
/// </summary>
/// <typeparam name="TValue">What the run answers with.</typeparam>
/// <param name="Value">The run's value.</param>
/// <param name="Fired">The rules that were not met and so fired, each with what its result policy came to.</param>
/// <param name="NotMeasured">The rules that were not judged because a value they name was not reported.</param>
/// <param name="NotJudged">The figures that could not be judged; when this is not empty, an empty <paramref name="Fired"/> does not say every evaluation was met.</param>
public sealed record Evaluated<TValue>(
    TValue Value, IReadOnlyList<EvaluationFired> Fired, IReadOnlyList<EvaluationNotMeasured> NotMeasured, IReadOnlyList<EvaluationNotJudged> NotJudged);
