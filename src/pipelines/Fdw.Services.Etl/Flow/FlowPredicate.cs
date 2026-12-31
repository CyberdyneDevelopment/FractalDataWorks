using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Etl.Predicates;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// Makes a row filter from the filter expression a pipeline already uses (FDW-1386): one expression language for stage filters,
/// output-node filters and splits.
/// </summary>
public static class FlowPredicate
{
    /// <summary>Reads a filter expression.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="expression">The expression, for example <c>Amount &gt; 100 AND Region = 'ERCOT'</c>.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The filter, or the failure that says why the expression cannot be read.</returns>
    [ReturnsResultCodes(20911, 21800, 21000, 91010)]
    public static Result<Func<IDictionary<string, object?>, Result<bool>>> FromExpression<TOwner>(string expression, ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(expression))
            return Failure.From(FlowLog<TOwner>.FilterExpressionRequired(logger));

        var parsed = RecordPredicates.Parse(expression, logger);
        if (parsed.IsCancelled)
        {
            return parsed.PassUp<Func<IDictionary<string, object?>, Result<bool>>>();
        }

        if (!parsed.HasSucceeded(out var parsedValue) || parsedValue is null)
        {
            return parsed.Caused(FlowLog<TOwner>.FilterInvalid(logger, expression, parsed.CurrentMessage)).PassUp<Func<IDictionary<string, object?>, Result<bool>>>();
        }

        var predicate = parsedValue;
        return Result<Func<IDictionary<string, object?>, Result<bool>>>.Succeeded(row => RecordPredicates.Judge(predicate, row, logger));
    }
}
