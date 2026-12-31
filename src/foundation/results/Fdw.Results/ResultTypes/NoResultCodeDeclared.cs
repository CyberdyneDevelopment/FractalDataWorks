using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of handing <see cref="ResultTypes"/> a failure that declares no result code (FDW-5475).
/// </summary>
/// <remarks>
/// Why a failure and not a guess: with no number there is no band to pass the failure up through, and choosing one would hide which
/// failure that was. The code that built the failure states no result code, which is its defect, so it is in the Internal category
/// as <see cref="MissingValue"/> is.
/// </remarks>
public static class NoResultCodeDeclared
{
    /// <summary>The message's code; 9 is the Internal category, an unexpected error in the code itself. 1000 and up is the package's own range (FDW-5557).</summary>
    public const string Code = "RESULTS-91003";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91003;

    /// <summary>Creates the message, one per failure, since a message carries its own time and correlation id.</summary>
    /// <param name="receivedMessage">The text of the failure's current message, to say which failure it was; empty when it has none.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(string receivedMessage) => GenericMessage.Create(
        MessageSeverity.Error,
        $"A failure declares no result code, so no result type can handle it: the code that built it states none. Its message: {receivedMessage}",
        Code,
        "Fdw.Results",
        ResultCode);
}
