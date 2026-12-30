using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// The failure of passing up a success as a result of another type (FDW-8212). Only a None, a failure or a cancel is passed up; a success is read.
/// </summary>
/// <remarks>
/// Why a named failure and not an exception: callers of <c>PassUp</c> sit inside endpoint construction and DI factories, where a throw would take
/// more down with it. Its own number, and not 1.x's 91001, because 91001 said the result carried no value, which a success does.
/// <para>
/// 9 is the Internal category, an unexpected error in the code itself, and 1000 and up is the package's own range.
/// </para>
/// </remarks>
public static class SuccessPassedUp
{
    /// <summary>The message's code.</summary>
    public const string Code = "RESULTS-91010";

    /// <summary>The message's result code, the number in <see cref="Code"/>.</summary>
    public const int ResultCode = 91010;

    /// <summary>Creates the message, one per pass-up, since a message carries its own time and correlation id.</summary>
    /// <param name="resultType">The name of the successful result's type.</param>
    /// <param name="targetType">The name of the type of the value it was passed up as.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(string resultType, string targetType) => GenericMessage.Create(
        MessageSeverity.Error,
        $"A successful {resultType} was passed up as a result of {targetType}. Only a None, a failure or a cancel is passed up; read a success's value with HasSucceeded.",
        Code,
        "Fdw.Results",
        ResultCode);
}
