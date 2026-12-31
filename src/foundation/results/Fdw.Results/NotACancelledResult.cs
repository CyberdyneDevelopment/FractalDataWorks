using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of handing the cancelled result type a result that is not cancelled (FDW-6060).
/// </summary>
/// <remarks>
/// Why a failure: the cancelled option passes a cancel up; a failure or a success handed to it is the caller picking the option by the wrong number,
/// which is the caller's defect, so it is in the Internal category as <see cref="NoResultTypeForCode"/> is.
/// </remarks>
public static class NotACancelledResult
{
    /// <summary>The message's code; 9 is the Internal category, an unexpected error in the code itself. 1000 and up is the package's own range (FDW-5557).</summary>
    public const string Code = "RESULTS-91008";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91008;

    /// <summary>Creates the message, one per refusal, since a message carries its own time and correlation id.</summary>
    /// <param name="statusName">The name of the status of the result the caller handed over.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(string statusName) => GenericMessage.Create(
        MessageSeverity.Error,
        $"The cancelled result type handles a cancelled result, and it was handed one with the status {statusName}. Look the option up with the code of the result.",
        Code,
        "Fdw.Results",
        ResultCode);
}
