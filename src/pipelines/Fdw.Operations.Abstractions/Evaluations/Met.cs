using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The case of an <see cref="Evaluated"/> whose run succeeded and no rule fired (FDW-7475).</summary>
/// <param name="NotMeasured">The rules that were not judged because a value they name was not reported.</param>
/// <param name="NotJudged">The figures that could not be judged; when this is not empty, not every evaluation is known to be met.</param>
public sealed record Met(IReadOnlyList<EvaluationNotMeasured> NotMeasured, IReadOnlyList<EvaluationNotJudged> NotJudged);

/// <summary>The case of an <see cref="Evaluated{TValue}"/> whose run succeeded and no rule fired (FDW-7475).</summary>
/// <typeparam name="TValue">What the run answers with.</typeparam>
/// <param name="Value">The run's value.</param>
/// <param name="NotMeasured">The rules that were not judged because a value they name was not reported.</param>
/// <param name="NotJudged">The figures that could not be judged; when this is not empty, not every evaluation is known to be met.</param>
public sealed record Met<TValue>(TValue Value, IReadOnlyList<EvaluationNotMeasured> NotMeasured, IReadOnlyList<EvaluationNotJudged> NotJudged)
    where TValue : notnull;
