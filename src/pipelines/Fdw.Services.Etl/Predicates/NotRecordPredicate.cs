using System.Collections.Generic;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Predicates;

/// <summary>A condition met when its part is not.</summary>
internal sealed class NotRecordPredicate(IRecordPredicate inner) : IRecordPredicate
{
    public bool Evaluate(IDictionary<string, object?> record) => !inner.Evaluate(record);

    public IGenericResult? Refusal(IDictionary<string, object?> record, ILogger logger) => inner.Refusal(record, logger);
}
