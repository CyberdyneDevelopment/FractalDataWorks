using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The case of an <see cref="Evaluated"/> whose run succeeded and at least one rule fired (FDW-7475). It is a condition, not an error: the policies of the
/// rules have already acted.
/// </summary>
/// <param name="Fired">The rules that were not met and so fired, each with what its result policy came to.</param>
/// <param name="NotMeasured">The rules that were not judged because a value they name was not reported.</param>
/// <param name="NotJudged">The figures that could not be judged.</param>
public sealed record Unmet(
    IReadOnlyList<EvaluationFired> Fired, IReadOnlyList<EvaluationNotMeasured> NotMeasured, IReadOnlyList<EvaluationNotJudged> NotJudged);

/// <summary>
/// The case of an <see cref="Evaluated{TValue}"/> whose run succeeded and at least one rule fired (FDW-7475). It is a condition, not an error: the run has
/// its value, and the policies of the rules have already acted.
/// </summary>
/// <typeparam name="TValue">What the run answers with.</typeparam>
/// <param name="Value">The run's value.</param>
/// <param name="Fired">The rules that were not met and so fired, each with what its result policy came to.</param>
/// <param name="NotMeasured">The rules that were not judged because a value they name was not reported.</param>
/// <param name="NotJudged">The figures that could not be judged.</param>
public sealed record Unmet<TValue>(
    TValue Value, IReadOnlyList<EvaluationFired> Fired, IReadOnlyList<EvaluationNotMeasured> NotMeasured, IReadOnlyList<EvaluationNotJudged> NotJudged)
    where TValue : notnull;
