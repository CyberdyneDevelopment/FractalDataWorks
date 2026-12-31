namespace Fdw.Results;

/// <summary>
/// Reads a "missing" failure as no value (FDW-10742), for a reader to which "not there" is an answer of its own and any other failure is not.
/// </summary>
/// <remarks>
/// A store answers a row that is not there with a <see cref="None"/> or with a failure of the missing category. After this, both are a None, and a
/// failure is always a read that broke: <c>if (!read.HasSucceeded(out var row)) return read.PassUp();</c>, then <c>if (row is null)</c>.
/// </remarks>
public static class MissingFailureExtensions
{
    /// <summary>Gives a None for a failure of the missing category.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>A None with the failure's messages for a missing failure; any other result as it is.</returns>
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(result))]
    public static Result<T> NoValueWhenMissing<T>(this Result<T> result) =>
        FailureCategory.IsMissing(result) ? Result<T>.NoValue([.. result.Messages]) : result;
}
