using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of asking <c>Success</c> to build a result from the cancelled code (FDW-6060).
/// </summary>
/// <remarks>
/// Why a named failure and not a throw: see <see cref="CancelledWithWrongCode"/>. The cancelled code carries Warning severity, which a result
/// built by <c>Success(code)</c> reads as a success, so a cancel built that way would claim to have succeeded. It is built with <c>Cancelled</c>.
/// </remarks>
public static class SuccessGivenCancelledCode
{
    /// <summary>The message's code; 9 is the Internal category, an unexpected error in the code itself. 1000 and up is the package's own range (FDW-5557).</summary>
    public const string Code = "RESULTS-91007";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91007;

    /// <summary>Creates the message, one per refusal, since a message carries its own time and correlation id.</summary>
    /// <returns>The message.</returns>
    public static IGenericMessage Message() => GenericMessage.Create(
        MessageSeverity.Error,
        "A successful result cannot have the cancelled code. A cancel is not a success: build it with Cancelled.",
        Code,
        "Fdw.Results",
        ResultCode);
}
