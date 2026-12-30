using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data;

/// <summary>Refuses a filter that would compare a date that carries a time zone offset with one that carries none (FDW-10361).</summary>
/// <remarks>
/// Every reader that applies a filter in memory asks this for each condition before it judges a row, so the refusal does not depend on which condition of
/// an OR is judged first.
/// </remarks>
public static class FilterOffsets
{
    /// <summary>Checks one condition against the value a row holds.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="actual">The row's value of the condition's field.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success; or the refusal, with the field and the operator.</returns>
    [ReturnsResultCodes(21005)]
    public static Result Check(IFilterCondition condition, object? actual, ILogger logger)
    {
        return condition.Operator is FilterOperatorBase op && op.MixesOffsets(actual, condition.Value)
            ? Refused(condition.PropertyName, op.Name, logger)
            : Result.Succeeded();
    }

    /// <summary>The refusal of a comparison of dates that mixes the two.</summary>
    /// <param name="field">The field whose dates were to be compared.</param>
    /// <param name="comparison">What was to compare them: an operator, a sort or a join.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal.</returns>
    [ReturnsResultCodes(21005)]
    public static Result Refused(string field, string comparison, ILogger logger) =>
        Failure.From(DataStoresResultCodes.ByName("DateOffsetsDiffer"), logger, ResultDetails.Create("Field", field, "Comparison", comparison));
}
