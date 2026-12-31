using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>The text a stored record keeps of a failure (FDW-11119): text written for a caller and the code, never the log's own line.</summary>
public static class FailureRecordText
{
    private const int CategoryBand = 10000;

    /// <summary>The text to keep of a result that did not succeed.</summary>
    /// <param name="failed">The failure or the cancel.</param>
    /// <returns>The step's sentence when it has one, the cause's client text or its category's, and the cause's code; a cancel's own message.</returns>
    /// <exception cref="System.InvalidOperationException">The result succeeded.</exception>
    public static string Of(Result failed)
    {
        var last = failed.FailureReason();
        if (failed.IsCancelled)
            return last.Message;

        var coded = failed.FirstFailureMessage();
        var cause = coded is { } found ? found.Message : last;
        var text = ClientTextOf(failed, cause, coded is { } counted ? counted.Number / CategoryBand : 0);

        if (!ReferenceEquals(last, cause) && last is IClientMessage { ClientText: { Length: > 0 } step })
            text = string.Concat(step, ": ", text);

        return cause.Code is { Length: > 0 } code ? string.Concat(text, " (", code, ")") : text;
    }

    // The order an HTTP answer takes its reason in: the result's own code, the cause's message, the category.
    private static string ClientTextOf(Result failed, IGenericMessage cause, int category)
    {
        if (failed.Code is { } own && own.FormatClientMessage(failed.Details) is { Length: > 0 } stated)
            return stated;

        return cause is IClientMessage { ClientText: { Length: > 0 } text } ? text : ResultCategories.ById(category).ClientMessage;
    }
}
