using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of asking <c>Cancelled</c> to build a cancelled result from a code that is not the cancelled code (FDW-6060).
/// </summary>
/// <remarks>
/// Why a named failure and not a throw: a result factory runs in endpoints and host phases, which must never throw (ee99604a). The code that
/// called <c>Cancelled</c> with another number has a defect of its own, so the failure is in the Internal category as <see cref="UnstatedFailure"/> is.
/// A cancel has one code, <c>CancelledResult.ResultCode</c> (10010); a failure with another code is built with <c>Failure</c>.
/// </remarks>
public static class CancelledWithWrongCode
{
    /// <summary>The message's code; 9 is the Internal category, an unexpected error in the code itself. 1000 and up is the package's own range (FDW-5557).</summary>
    public const string Code = "RESULTS-91005";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91005;

    /// <summary>Creates the message, one per refusal, since a message carries its own time and correlation id.</summary>
    /// <param name="code">The number of the code the caller handed over.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(int code) => GenericMessage.Create(
        MessageSeverity.Error,
        $"A cancelled result has the code {CancelledResult.ResultCode} and no other, and it was given {code}. Build a failure with Failure, or give the cancel its own code.",
        Code,
        "Fdw.Results",
        ResultCode);
}
