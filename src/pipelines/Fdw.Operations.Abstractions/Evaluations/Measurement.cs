using System;
using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// What one evaluator measured on one subject (FDW-9499): the values of the fields its type declares, which a rule's criteria read; or that it could not judge the subject,
/// and why. A subject not judged is neither a fire nor a clear: no rule is matched against it.
/// </summary>
public sealed class Measurement
{
    private Measurement(IReadOnlyDictionary<string, object?> values, INotJudgedReason? notJudged, string detail, string occurrenceKey)
    {
        Values = values;
        NotJudged = notJudged;
        Detail = detail;
        OccurrenceKey = occurrenceKey;
    }

    /// <summary>Gets the measured values, by field name; empty when the subject was not judged.</summary>
    public IReadOnlyDictionary<string, object?> Values { get; }

    /// <summary>Gets why the subject was not judged; none when it was.</summary>
    public INotJudgedReason? NotJudged { get; }

    /// <summary>Gets a sentence saying what kept the subject from being judged; empty when it was judged.</summary>
    public string Detail { get; }

    /// <summary>
    /// Gets which occurrence of the subject was measured (FDW-9502): a rule that fires on entry fires once for each occurrence, so an ExecutionMonitor fires once for each
    /// late run or missing fire. Empty for a subject judged as one, which is every type but ExecutionMonitor.
    /// </summary>
    public string OccurrenceKey { get; }

    /// <summary>Gets a value indicating whether the subject was judged.</summary>
    public bool IsJudged => NotJudged is null;

    /// <summary>A measurement of the values the evaluator read.</summary>
    /// <param name="values">The values, by field name.</param>
    /// <returns>The measurement.</returns>
    public static Measurement Of(IReadOnlyDictionary<string, object?> values) => new(values, null, string.Empty, string.Empty);

    /// <summary>A measurement of the values the evaluator read on one occurrence of the subject (FDW-9502).</summary>
    /// <param name="values">The values, by field name.</param>
    /// <param name="occurrenceKey">Which occurrence was measured, such as a run's execution Id or a fire's due time.</param>
    /// <returns>The measurement.</returns>
    public static Measurement Of(IReadOnlyDictionary<string, object?> values, string occurrenceKey) => new(values, null, string.Empty, occurrenceKey);

    /// <summary>A measurement that could not be taken.</summary>
    /// <param name="reason">Why the subject was not judged.</param>
    /// <param name="detail">A sentence saying what kept it from being judged, with the figures that did.</param>
    /// <returns>The measurement.</returns>
    public static Measurement NotJudgedFor(INotJudgedReason reason, string detail) => new(new Dictionary<string, object?>(StringComparer.Ordinal), reason, detail, string.Empty);
}
