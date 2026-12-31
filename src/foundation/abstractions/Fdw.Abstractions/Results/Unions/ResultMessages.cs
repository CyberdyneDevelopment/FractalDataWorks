using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// The code, messages and details the result unions build for themselves (FDW-8476).
/// </summary>
internal static class ResultMessages
{
    /// <summary>Gets the cancelled code, 10010, from its collection.</summary>
    /// <returns>The cancelled code.</returns>
    public static IResultCode CancelledCode() => ResultsResultCodes.ByName("Cancelled");

    /// <summary>
    /// Makes the message a cancel adds when chained under a code: the code's text, without its number, so the cancel stays one from which no
    /// failure number is read.
    /// </summary>
    /// <param name="code">The outer code.</param>
    /// <param name="details">The details to format into its text, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    [ReturnsResultCodes]
    public static GenericMessage OuterMessage(IResultCode code, IResultDetails? details) =>
        GenericMessage.Create(MessageSeverity.Warning, code.FormatMessage(details), code.Code, code.Domain);

    /// <summary>Makes the message of a result built from a code: the code's text and number.</summary>
    /// <param name="code">The code.</param>
    /// <param name="severity">The message's severity.</param>
    /// <param name="details">The details to format into its text, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static GenericMessage CodeMessage(IResultCode code, MessageSeverity severity, IResultDetails? details) =>
        GenericMessage.Create(severity, code.FormatMessage(details), code.Code, code.Domain, code.Id);

    /// <summary>Gives the held details with the added ones over them, in a new instance; the held details are read, never changed.</summary>
    /// <param name="existing">The details held, or <see langword="null"/>.</param>
    /// <param name="added">The details added.</param>
    /// <returns>The merged details.</returns>
    public static IResultDetails MergeDetails(IResultDetails? existing, IResultDetails added)
    {
        if (existing is null)
        {
            return added;
        }

        var merged = ResultDetails.Create();
        foreach (var pair in existing.Data)
        {
            _ = merged.With(pair.Key, pair.Value);
        }

        foreach (var pair in added.Data)
        {
            _ = merged.With(pair.Key, pair.Value);
        }

        return merged;
    }
}
