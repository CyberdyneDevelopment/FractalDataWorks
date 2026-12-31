using System.Collections.Generic;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Predicates;

/// <summary>A condition on whether a field holds nothing (<c>== null</c>) or something (<c>!= null</c>).</summary>
internal sealed class NullCheckRecordPredicate(string fieldName, bool wantsNull) : IRecordPredicate
{
    public bool Evaluate(IDictionary<string, object?> record)
    {
        var holdsSomething = record.TryGetValue(fieldName, out var value) && value is not null;
        return wantsNull ? !holdsSomething : holdsSomething;
    }

    [ReturnsResultCodes]
    public Result Refusal(IDictionary<string, object?> record, ILogger logger) => Result.Succeeded();
}
