namespace Fdw.Results;

/// <summary>
/// Reads the result code a dispatch looks its option up by, <c>ResultTypes.ByCode(result.ResultCode()).Process&lt;T&gt;(result, context)</c>,
/// for a failure and for a cancel alike (FDW-6063).
/// </summary>
/// <remarks>
/// Why a reader of its own: <see cref="FailureResultCodeExtensions.FailureResultCode(Result)"/> rightly answers nothing for a cancel, so a dispatch keyed
/// on it sent a cancel to <see cref="ResultTypes.NotFound"/>, which made it the failure NoResultCodeDeclared (91003). The result's case
/// answers; no message's number decides whether a result is cancelled.
/// </remarks>
public static class ResultCodeExtensions
{
    /// <summary>Gets the result code a dispatch looks the option of a result up by.</summary>
    /// <param name="result">The result to read.</param>
    /// <returns>A failure's failure code, a cancel's code (10010); <see langword="null"/> for a success or a None, which no option handles.</returns>
    public static int? ResultCode(this Result result) => result.Case.ResultCode;

    /// <summary>Gets the result code a dispatch looks the option of a result up by.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result to read.</param>
    /// <returns>A failure's failure code, a cancel's code (10010); <see langword="null"/> for a success or a None, which no option handles.</returns>
    public static int? ResultCode<T>(this Result<T> result) => result.Case.ResultCode;

    /// <summary>Gets the result code a dispatch looks the option of an unsuccessful result up by.</summary>
    /// <param name="result">The result to read.</param>
    /// <returns>A failure's failure code, a cancel's code (10010).</returns>
    public static int? ResultCode(this Unsuccessful result) => result.Case.ResultCode;
}
