using System.Collections.Generic;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Predicates;

/// <summary>
/// A condition over one record, read once from text and then asked of every record.
/// </summary>
/// <remarks>
/// Why: a Filter stage and a Validate check both state their condition as text in the pipeline's own condition language
/// (see <see cref="RecordPredicates"/>). Reading the text once, before any record is seen, is what lets a condition that
/// cannot be read be refused up front instead of being applied to the data as a guess. This is not the
/// <c>IExpressionEvaluator</c> of the Etl abstractions: no implementation of that interface is wired into a pipeline, so
/// the calculation-engine path is not used here.
/// </remarks>
public interface IRecordPredicate
{
    /// <summary>
    /// Gets whether the record meets the condition.
    /// </summary>
    /// <param name="record">The record, by field name.</param>
    /// <returns><see langword="true"/> when the record meets the condition.</returns>
    /// <remarks>Ask <see cref="Refusal"/> first: a condition that would compare two dates of which one has no time zone offset has no answer.</remarks>
    bool Evaluate(IDictionary<string, object?> record);

    /// <summary>
    /// Refuses the record when the condition would compare a date that has a time zone offset with one that has none (FDW-10370).
    /// </summary>
    /// <param name="record">The record, by field name.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success when the condition can be judged; or the refusal, with the field.</returns>
    [ReturnsResultCodes(21005)]
    Result Refusal(IDictionary<string, object?> record, ILogger logger);
}
