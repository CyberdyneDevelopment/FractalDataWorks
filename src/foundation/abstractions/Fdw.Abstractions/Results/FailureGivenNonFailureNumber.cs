using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of asking <c>Failure</c> or <c>Chain</c> to build a failed result from a number below the failure numbers (FDW-6067).
/// </summary>
/// <remarks>
/// Why a named failure and not a throw: see <see cref="CancelledWithWrongCode"/>. Band 1 (below 20000) holds successes, progress and the cancelled
/// code 10010, none of which is a failure: a failure built from one would claim a category it has not. A cancel is built with <c>Cancelled</c>, a
/// success with <c>Success</c>, and a failure from a failure number. FDW069 reports the same use where it is written.
/// </remarks>
public static class FailureGivenNonFailureNumber
{
    /// <summary>The message's code; 9 is the Internal category, an unexpected error in the code itself. 1000 and up is the package's own range (FDW-5557).</summary>
    public const string Code = "RESULTS-91009";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91009;

    /// <summary>Creates the message, one per refusal, since a message carries its own time and correlation id.</summary>
    /// <param name="number">The number the caller handed over.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(int number) => GenericMessage.Create(
        MessageSeverity.Error,
        $"A failed result is built from a failure number, {FailureNumbers.First} or more, and it was given {number}. Build a cancel with Cancelled, a success with Success, and a failure from a failure number.",
        Code,
        "Fdw.Results",
        ResultCode);
}
