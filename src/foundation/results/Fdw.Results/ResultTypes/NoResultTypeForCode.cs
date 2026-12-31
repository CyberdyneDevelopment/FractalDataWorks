using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of handing <see cref="ResultTypes"/> a failure whose result code has no option and whose band has none (FDW-5475).
/// </summary>
/// <remarks>
/// Why a failure: a code that reaches no option would otherwise be dropped or passed up unexamined. Like
/// <see cref="NoResultCodeDeclared"/> it is the Internal category: the code that built the failure used a number nothing handles.
/// </remarks>
public static class NoResultTypeForCode
{
    /// <summary>The message's code; 9 is the Internal category, an unexpected error in the code itself. 1000 and up is the package's own range (FDW-5557).</summary>
    public const string Code = "RESULTS-91004";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91004;

    /// <summary>Creates the message, one per failure, since a message carries its own time and correlation id.</summary>
    /// <param name="code">The result code no option handles.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(int code) => GenericMessage.Create(
        MessageSeverity.Error,
        $"No result type handles result code {code}: no option has this code and none handles its band, {code / 10000}.",
        Code,
        "Fdw.Results",
        ResultCode);
}
