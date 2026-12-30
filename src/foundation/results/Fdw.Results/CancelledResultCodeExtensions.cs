namespace Fdw.Results;

/// <summary>
/// Reads the result code of a cancelled result, the number <c>ResultTypes.ByCode</c> takes for it (FDW-6060).
/// </summary>
/// <remarks>
/// Why beside <see cref="FailureResultCodeExtensions"/>: <c>FailureResultCode()</c> reads the number of a failure message, 20000 and up, and
/// rightly answers nothing for a cancel. A cancel's code is the one the result carries, 10010.
/// </remarks>
public static class CancelledResultCodeExtensions
{
    /// <summary>Gets the code number of a cancel held by a result. No number is made up for another case.</summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The cancel's code number, 10010; <see langword="null"/> for any other case.</returns>
    public static int? CancelledResultCode(this Result result) => result.Case.CancelledResultCode;

    /// <summary>Gets the code number of a cancel held by a result. No number is made up for another case.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result to read.</param>
    /// <returns>The cancel's code number, 10010; <see langword="null"/> for any other case.</returns>
    public static int? CancelledResultCode<T>(this Result<T> result) => result.Case.CancelledResultCode;

    /// <summary>Gets the code number of a cancel held by an unsuccessful result.</summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The cancel's code number, 10010; <see langword="null"/> for a failure.</returns>
    public static int? CancelledResultCode(this Unsuccessful result) => result.Case.CancelledResultCode;
}
