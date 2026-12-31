using Fdw.Messages;

namespace Fdw.Results;

/// <summary>
/// Why a result union holds no value, read as on 1.x (FDW-8212): <c>FailureReason()</c> and <c>NoValueReason()</c> keep their names, so the
/// migration fix moves a reader by renaming its result's type and leaves the call as it is.
/// </summary>
/// <remarks>
/// <para>
/// Why extension methods and not members: what a reason returns is what the result it is read from carries, and a code reader is told that by
/// <see cref="ReturnsCodesOfArgumentAttribute"/>, which names a parameter. The receiver of an extension is one; the receiver of a member is not.
/// </para>
/// <para>
/// Each case answers for itself, so nothing here switches over the cases: a failure and a cancel give their own last message (a cancel with none
/// gives its cancel message, 10010), a None gives <see cref="MissingValue"/>, and a success throws, as it did on 1.x.
/// </para>
/// <para>
/// Why the codes listed: the 1.x readers listed what they made themselves (<see cref="UnstatedFailure"/>, <see cref="MissingValue"/>). Here a
/// failure built with no message holds <see cref="UnstatedFailure"/>, a cancel with none gives its cancel message (10010), and a None gives
/// <see cref="MissingValue"/>, so each reader lists those its result can give besides the codes of the result it reads.
/// </para>
/// <para>
/// Three answers differ from 1.x:
/// <list type="bullet">
/// <item>A None reaches a failure path wherever its value type cannot hold null (HasSucceeded answers no), and a reader on a failure path must
/// not throw, so its <c>FailureReason()</c> gives <see cref="MissingValue"/> where a 1.x success holding null threw.</item>
/// <item>A cancel that holds no message gives its cancel message (10010), where 1.x gave <see cref="UnstatedFailure"/>: a cancel's reason is
/// not read as a failure's.</item>
/// <item>A success throws the same text for both readers ("A successful result has no failure reason."), since the case cannot tell which
/// reader asked; 1.x's <c>NoValueReason()</c> threw its own text.</item>
/// </list>
/// </para>
/// </remarks>
public static class ResultReasons
{
    /// <summary>Gives why a result with no value did not succeed.</summary>
    /// <param name="result">The result, a failure or a cancel.</param>
    /// <returns>The failure's or the cancel's last message.</returns>
    /// <exception cref="System.InvalidOperationException">The result is a success.</exception>
    [ReturnsCodesOfArgument(nameof(result))]
    [ReturnsResultCodes(UnstatedFailure.ResultCode, CancelledResult.ResultCode)]
    public static IGenericMessage FailureReason(this Result result) => result.Case.Reason(nameof(Result));

    /// <summary>Gives why a result did not succeed with a value.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result, a None, a failure or a cancel.</param>
    /// <returns>The failure's or the cancel's last message, or for a None the message <see cref="MissingValue"/>.</returns>
    /// <exception cref="System.InvalidOperationException">The result is a success with a value.</exception>
    [ReturnsCodesOfArgument(nameof(result))]
    [ReturnsResultCodes(UnstatedFailure.ResultCode, CancelledResult.ResultCode, MissingValue.ResultCode)]
    public static IGenericMessage FailureReason<T>(this Result<T> result) => result.Case.Reason(typeof(T).Name);

    /// <summary>Gives why a result holds no value: the same answer as <see cref="FailureReason{T}(Result{T})"/>, kept under its 1.x name.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result, a None, a failure or a cancel.</param>
    /// <returns>The failure's or the cancel's last message, or for a None the message <see cref="MissingValue"/>.</returns>
    /// <exception cref="System.InvalidOperationException">The result is a success with a value.</exception>
    [ReturnsCodesOfArgument(nameof(result))]
    [ReturnsResultCodes(UnstatedFailure.ResultCode, CancelledResult.ResultCode, MissingValue.ResultCode)]
    public static IGenericMessage NoValueReason<T>(this Result<T> result) => result.Case.Reason(typeof(T).Name);

    /// <summary>Gives why an unsuccessful result did not succeed.</summary>
    /// <param name="result">The failure or the cancel.</param>
    /// <returns>The failure's or the cancel's last message.</returns>
    [ReturnsCodesOfArgument(nameof(result))]
    [ReturnsResultCodes(UnstatedFailure.ResultCode, CancelledResult.ResultCode)]
    public static IGenericMessage FailureReason(this Unsuccessful result) => result.Case.Reason(nameof(Unsuccessful));
}
