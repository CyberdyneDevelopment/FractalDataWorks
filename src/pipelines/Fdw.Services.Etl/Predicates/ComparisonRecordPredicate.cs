using System.Collections.Generic;
using Fdw.Data;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Predicates;

/// <summary>A condition comparing a field with a value: <c>==</c>, <c>!=</c>, <c>&gt;=</c>, <c>&lt;=</c>, <c>&gt;</c> or <c>&lt;</c>. A field with no value is never greater or less than anything.</summary>
internal sealed class ComparisonRecordPredicate(string fieldName, string comparator, string text, IRecordOrdering ordering) : IRecordPredicate
{
    // Equality compares the text of the two values, so it reads no moment.
    private bool ComparesText =>
        string.Equals(comparator, RecordPredicateKeywords.Equal, System.StringComparison.Ordinal)
        || string.Equals(comparator, RecordPredicateKeywords.NotEqual, System.StringComparison.Ordinal);

    [ReturnsResultCodes(21005)]
    public Result Refusal(IDictionary<string, object?> record, ILogger logger) =>
        !ComparesText && RecordValues.MixesOffsets(record, fieldName, text) ? FilterOffsets.Refused(fieldName, comparator, logger) : Result.Succeeded();

    public bool Evaluate(IDictionary<string, object?> record)
    {
        if (string.Equals(comparator, RecordPredicateKeywords.Equal, System.StringComparison.Ordinal))
        {
            return RecordValues.TextEquals(record, fieldName, text);
        }

        if (string.Equals(comparator, RecordPredicateKeywords.NotEqual, System.StringComparison.Ordinal))
        {
            return !RecordValues.TextEquals(record, fieldName, text);
        }

        var order = RecordValues.Order(record, fieldName, text);
        if (order is null)
        {
            return false;
        }

        return ordering.Holds(order.Value);
    }
}
