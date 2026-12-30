using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>What reporting a subject values came to (FDW-3936).</summary>
/// <param name="EvaluationsJudged">How many enabled evaluations were attached to the subject. A subject with none is not judged, and this is 0.</param>
/// <param name="Fired">The rules that matched, in the order they were judged, with what their consequence came to.</param>
/// <param name="NotMeasured">The rules that were not judged for want of a reported value.</param>
public sealed record EvaluationReport(int EvaluationsJudged, IReadOnlyList<EvaluationFired> Fired, IReadOnlyList<EvaluationNotMeasured> NotMeasured)
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationReport"/> record, with the evaluations that could not judge the subject (FDW-9499).</summary>
    /// <param name="evaluationsJudged">How many enabled evaluations were attached to the subject.</param>
    /// <param name="fired">The rules that matched, in the order they were judged, with what their policy came to.</param>
    /// <param name="notMeasured">The rules that were not judged for want of a measured value.</param>
    /// <param name="notJudged">The evaluations whose evaluator could not judge the subject, each with its reason.</param>
    public EvaluationReport(
        int evaluationsJudged, IReadOnlyList<EvaluationFired> fired, IReadOnlyList<EvaluationNotMeasured> notMeasured, IReadOnlyList<EvaluationUnjudged> notJudged)
        : this(evaluationsJudged, fired, notMeasured)
    {
        NotJudged = notJudged;
    }

    /// <summary>
    /// Gets the evaluations whose evaluator could not judge the subject (FDW-9499), each with its reason. Empty for a report of the 1.8.0 evaluator, which measured nothing of
    /// its own.
    /// </summary>
    public IReadOnlyList<EvaluationUnjudged> NotJudged { get; private init; } = [];
}
