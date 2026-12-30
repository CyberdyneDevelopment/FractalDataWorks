using System.Collections.Generic;
using System.Globalization;
using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure numbers (FDW-6067): a failed result is built from a number of 20000 or more, and band 1 (below it) holds successes, progress and the
/// cancelled code. Reads a message's number the way <c>FailureCategory</c> does, from its <c>PREFIX-NNNNN</c> code.
/// </summary>
internal static class FailureNumbers
{
    /// <summary>The first failure number.</summary>
    public const int First = 20000;

    // Why an array: LastIndexOfAny has no StringComparison overload, so CA1307 asks for none on net11.0, and netstandard2.0 has it too.
    private static readonly char[] CodeSeparator = ['-'];

    /// <summary>Reads the number of a message's code.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The number; null when the message carries no code, or a code with no number after its last dash.</returns>
    public static int? Of(IGenericMessage? message)
    {
        if (message?.Code is not { Length: > 0 } text)
            return null;

        var dash = text.LastIndexOfAny(CodeSeparator);
        return dash >= 0 && int.TryParse(text.Substring(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>Says which number a failure built from one message is refused for.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The message's number when it is below the failure numbers; null when it is a failure number or the message carries none.</returns>
    public static int? Refused(IGenericMessage? message) => Of(message) is { } number && number < First ? number : null;

    /// <summary>Says which number a failure built from several messages is refused for.</summary>
    /// <remarks>
    /// Why only when none is a failure number: a failure is classified by its first failure number (<c>FailureCategory</c>), and a failure
    /// may carry progress messages beside the message that states it. One built from band-1 numbers alone states no failure.
    /// </remarks>
    /// <param name="messages">The messages.</param>
    /// <returns>The first number below the failure numbers when no message carries a failure number; otherwise null.</returns>
    public static int? Refused(IEnumerable<IGenericMessage>? messages)
    {
        if (messages is null)
            return null;

        int? firstBelow = null;
        foreach (var message in messages)
        {
            if (Of(message) is not { } number)
                continue;

            if (number >= First)
                return null;

            firstBelow ??= number;
        }

        return firstBelow;
    }
}
