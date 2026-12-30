using System;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// Makes a loop condition from the filter expression language a pipeline already uses (FDW-1403): the variables in scope are
/// the fields the expression names.
/// </summary>
public static class FlowCondition
{
    /// <summary>Reads a condition such as <c>Attempt &lt; 5 AND Status != 'Done'</c>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="expression">The expression.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The condition, or the failure that says why the expression cannot be read.</returns>
    [ReturnsResultCodes(20911, 21800, 91010, 21000)]
    public static Result<Func<FlowVariables, Result<bool>>> FromExpression<TOwner>(string expression, ILogger<TOwner> logger)
    {
        var predicate = FlowPredicate.FromExpression(expression, logger);
        if (!predicate.HasSucceeded(out var predicateValue) || predicateValue is null)
        {
            return predicate.PassUp<Func<FlowVariables, Result<bool>>>();
        }

        var filter = predicateValue;
        return Result<Func<FlowVariables, Result<bool>>>.Succeeded(variables => filter(variables.Snapshot()));
    }
}
