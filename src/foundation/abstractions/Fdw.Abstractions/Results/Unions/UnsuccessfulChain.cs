using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// Walks a failure or cancel and its causes (FDW-8210). One place, because both cases read their chain the same way.
/// </summary>
/// <remarks>
/// Why <c>HasValue</c> and not a pattern: a pattern on a union reads the case it holds, and the next link is needed as the union.
/// </remarks>
internal static class UnsuccessfulChain
{
    /// <summary>Gets the codes of every link that has one, outermost first.</summary>
    /// <param name="start">The outermost link.</param>
    /// <returns>The codes.</returns>
    public static IReadOnlyList<IResultCode> Codes(Unsuccessful start)
    {
        var codes = new List<IResultCode>();
        for (Unsuccessful? link = start; link.HasValue; link = link.GetValueOrDefault().Cause)
        {
            if (link.GetValueOrDefault().Code is { } code)
                codes.Add(code);
        }

        return codes.AsReadOnly();
    }

    /// <summary>Gets the details of every link that has them, outermost first (FDW-8212).</summary>
    /// <param name="start">The outermost link.</param>
    /// <returns>The details.</returns>
    public static IReadOnlyList<IResultDetails> Details(Unsuccessful start)
    {
        var details = new List<IResultDetails>();
        for (Unsuccessful? link = start; link.HasValue; link = link.GetValueOrDefault().Cause)
        {
            if (link.GetValueOrDefault().Details is { } held)
                details.Add(held);
        }

        return details.AsReadOnly();
    }

    /// <summary>Gets the innermost link.</summary>
    /// <param name="start">The outermost link.</param>
    /// <returns>The link with no cause.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Unsuccessful Root(Unsuccessful start)
    {
        var root = start;
        for (var cause = root.Cause; cause.HasValue; cause = root.Cause)
            root = cause.GetValueOrDefault();

        return root;
    }

    /// <summary>
    /// Gets the first number of 20000 or more that a message carries, link by link from the outermost, as
    /// <c>FailureResultCodeExtensions.FailureResultCode</c> reads it.
    /// </summary>
    /// <param name="start">The outermost link, a failure.</param>
    /// <returns>The number, or <see langword="null"/> when no message carries one.</returns>
    public static int? FailureNumber(Unsuccessful start)
    {
        for (Unsuccessful? link = start; link.HasValue; link = link.GetValueOrDefault().Cause)
        {
            foreach (var message in link.GetValueOrDefault().Messages)
            {
                if (message is IResultCodedMessage { ResultCode: >= FailureNumbers.First } coded)
                    return coded.ResultCode;
            }
        }

        return null;
    }
}
