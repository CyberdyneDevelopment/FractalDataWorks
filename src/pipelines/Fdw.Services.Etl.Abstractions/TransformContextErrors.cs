using System.Collections.Generic;
using System.Linq;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions;

/// <summary>Reports a refused record on a transform context.</summary>
public static class TransformContextErrors
{
    /// <summary>Reports the failure of one record.</summary>
    /// <param name="context">The context.</param>
    /// <param name="refusal">The failure, every message of which is reported.</param>
    /// <param name="record">The failed record.</param>
    public static void ReportError(this ITransformContext context, Result refusal, IDictionary<string, object?> record)
    {
        context.ReportError(string.Join("; ", refusal.Messages.Select(message => message.Message)), record);
    }
}
