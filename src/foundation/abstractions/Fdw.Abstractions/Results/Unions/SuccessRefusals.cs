using System;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// What <c>Result.Succeeded</c> and <c>Result&lt;T&gt;.Succeeded</c> refuse (FDW-8210). One place, so the two cannot differ.
/// </summary>
internal static class SuccessRefusals
{
    /// <summary>Says what a success built from a code is refused with.</summary>
    /// <param name="code">The code.</param>
    /// <param name="details">The details given with it.</param>
    /// <returns>
    /// <see cref="SuccessGivenCancelledCode"/> for the cancelled code; a failure stated by the code itself when its severity is not a
    /// success, whatever its number; otherwise <see langword="null"/>.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Failure? Of(IResultCode code, IResultDetails? details)
    {
        if (code.Id == CancelledResult.ResultCode)
            return Failure.From(SuccessGivenCancelledCode.Message());

        return code.Severity.IsSuccess ? null : Failure.Stated(code, details);
    }

    /// <summary>Says what a success built from a status is refused with.</summary>
    /// <param name="status">The status.</param>
    /// <returns><see cref="SuccessGivenNonSuccessStatus"/> for a status that is not a success; otherwise <see langword="null"/>.</returns>
    [ReturnsResultCodes(SuccessGivenNonSuccessStatus.ResultCode)]
    public static Failure? Of(IResultStatus status) =>
        status.IsSuccess ? null : Failure.From(SuccessGivenNonSuccessStatus.Message(status.Name));

    /// <summary>
    /// Refuses a success handed on as a cause (FDW-8212, DR-12631): ArgumentException for the parameter <c>cause</c>, the type and the parameter
    /// name 1.x's Caused gave, so a catch moved from 1.x still catches it.
    /// </summary>
    /// <param name="cause">The success read as a cause.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="ArgumentException">Always: a success has nothing to carry.</exception>
    [ReturnsResultCodes]
    public static Unsuccessful AsCause(IResultCase cause) =>
        throw new ArgumentException("A cause is a failure; a success has nothing to carry.", nameof(cause));
}
