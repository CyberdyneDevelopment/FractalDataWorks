using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of asking <c>Success</c> to build a result with a status that is not a success (FDW-6060).
/// </summary>
/// <remarks>
/// Why a named failure and not a throw: see <see cref="CancelledWithWrongCode"/>. A success whose status says failure or cancelled would be read as a success by
/// <c>IsSuccess</c> and as something else by its status, so it is refused where it is made. A cancel is built with <c>Cancelled</c>.
/// </remarks>
public static class SuccessGivenNonSuccessStatus
{
    /// <summary>The message's code; 9 is the Internal category, an unexpected error in the code itself. 1000 and up is the package's own range (FDW-5557).</summary>
    public const string Code = "RESULTS-91006";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91006;

    /// <summary>Creates the message, one per refusal, since a message carries its own time and correlation id.</summary>
    /// <param name="statusName">The name of the status the caller handed over.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(string statusName) => GenericMessage.Create(
        MessageSeverity.Error,
        $"A successful result cannot have the status {statusName}, which is not a success. Build a failure with Failure and a cancel with Cancelled.",
        Code,
        "Fdw.Results",
        ResultCode);
}
