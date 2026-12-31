using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>What every case of a <see cref="Result{T}"/> also has (FDW-8436).</summary>
internal interface IValueResultCase : IResultCase
{
    /// <summary>
    /// Gives this case as a result of a base type or interface of the value's type. <see cref="ResultConversions.As{T, TOther}"/> is the only caller,
    /// and its constraint makes the value's type convert to <typeparamref name="TOther"/>.
    /// </summary>
    /// <typeparam name="TOther">The type of the value of the result given.</typeparam>
    /// <returns>A success with the same value and everything else; any other case as it is.</returns>
    Result<TOther> As<TOther>();

    /// <summary>Says whether the result succeeded, and gives its value (FDW-8212).</summary>
    /// <typeparam name="TValue">The type of the value; the result's own <c>T</c>, which <see cref="Result{T}.HasSucceeded"/> is the only caller of.</typeparam>
    /// <param name="value">The value of a success; <see langword="null"/> for a None that answers true; not to be read when the answer is false.</param>
    /// <returns>
    /// <see langword="true"/> for a success, and for a None where <typeparamref name="TValue"/> can hold null; <see langword="false"/> for a None of
    /// any other value type, a failure or a cancel.
    /// </returns>
    bool HasSucceeded<TValue>(out TValue? value);

    /// <summary>Gives this case as a result with no value (FDW-8212).</summary>
    /// <returns>A success for a success or a None, with the same status, code, messages and details; a failure or a cancel as it is.</returns>
    Result WithoutValue();

    /// <summary>Passes this case up from a method that answers no value (FDW-8859).</summary>
    /// <param name="valueType">The name of the result's value type, for the message of a missing value.</param>
    /// <returns>A failure or a cancel as it is; for a None, a failure with <see cref="MissingValue"/>; for a success, the failure <see cref="SuccessPassedUp"/>.</returns>
    Result PassUp(string valueType);

    /// <summary>Gives the case with details added, for <c>Result&lt;T&gt;.WithDetails</c> (FDW-8212).</summary>
    /// <param name="details">The details to add; a key the case already holds takes the new value.</param>
    /// <returns>The same case, value and outcome with the details added.</returns>
    IValueResultCase WithDetailsValue(IResultDetails details);
}
