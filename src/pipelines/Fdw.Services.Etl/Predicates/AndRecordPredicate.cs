using System.Collections.Generic;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Predicates;

/// <summary>A condition met when both of its parts are.</summary>
internal sealed class AndRecordPredicate(IRecordPredicate left, IRecordPredicate right) : IRecordPredicate
{
    public bool Evaluate(IDictionary<string, object?> record) => left.Evaluate(record) && right.Evaluate(record);

    [ReturnsResultCodes(21005)]
    public Result Refusal(IDictionary<string, object?> record, ILogger logger) =>
        left.Refusal(record, logger) is { IsSuccess: false } refused ? refused : right.Refusal(record, logger);
}
