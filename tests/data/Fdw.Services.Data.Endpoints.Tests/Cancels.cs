using Fdw.Results;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-7096: the cancel a stand-in answers, and the check every cancel test makes at the caller: the cancel comes back whole, not as a failure.
/// </summary>
internal static class Cancels
{
    /// <summary>The cancel a result-returning stand-in answers.</summary>
    public static Result<T> Of<T>() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    /// <summary>The cancel a stand-in that returns no value answers.</summary>
    public static Result Plain() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    /// <summary>Checks that <paramref name="result"/> is the cancel: not a success, not a failure, code 10010.</summary>
    public static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
