namespace Fdw.Results;

/// <summary>
/// Reads the result code of a failed result: the number its first failure message carries (FDW-5474, FDW-5688).
/// </summary>
/// <remarks>
/// Why beside <see cref="FailureMessageExtensions"/> and <see cref="FailureCategory"/> and not in them: those read the digits of a
/// message's Code text, which every message has, and they keep doing so until they are moved onto the number (FDW-5479). A
/// message's result code is its own number, the EventId of the method that made it. This reader takes only the number a message
/// carries and finds none for a message that carries none; it never falls back to the Code text. A cancel answers none whatever numbers its
/// messages carry (FDW-6060): the number a caller added to a cancel it passed up is that caller's own.
/// </remarks>
public static class FailureResultCodeExtensions
{
    /// <summary>
    /// Gets the result code of a failure: the number of its first message numbered 20000 or more, then of its causes'. Success and
    /// progress numbers are skipped.
    /// </summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The number; <see langword="null"/> for any other case, a cancel included, or a failure no message of which carries one.</returns>
    public static int? FailureResultCode(this Result result) => result.Case.FailureResultCode;

    /// <summary>
    /// Gets the result code of a failure: the number of its first message numbered 20000 or more, then of its causes'. Success and
    /// progress numbers are skipped.
    /// </summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result to read.</param>
    /// <returns>The number; <see langword="null"/> for any other case, a cancel included, or a failure no message of which carries one.</returns>
    public static int? FailureResultCode<T>(this Result<T> result) => result.Case.FailureResultCode;

    /// <summary>
    /// Gets the result code of a failure held by an unsuccessful result: the number of its first message numbered 20000 or more, then of its
    /// causes'.
    /// </summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The number; <see langword="null"/> for a cancel, or a failure no message of which carries one.</returns>
    public static int? FailureResultCode(this Unsuccessful result) => result.Case.FailureResultCode;
}
