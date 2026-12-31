using Fdw.Collections;

namespace Fdw.Results;

/// <summary>
/// A result type: what handles a failure received by its result code or by its category band (FDW-5475).
/// </summary>
public interface IResultType : ITypeOption<int, ResultTypeBase>
{
    /// <summary>
    /// Gets the HTTP status a request answers with when its result reaches this option (FDW-6063). The HTTP mapper reads it from the option
    /// it looks the result's code up by, so no outcome needs a case of its own there.
    /// </summary>
    int HttpStatus { get; }

    /// <summary>
    /// Gets the client-safe, generic text a request answers with for the codes this option handles. Never echoes raw failure detail.
    /// </summary>
    string ClientMessage { get; }

    /// <summary>
    /// Gets what a client can do about it, or <see langword="null"/> when nothing applies.
    /// </summary>
    string? ClientAction { get; }

    /// <summary>
    /// Gets whether a client may retry a request whose result reached this option.
    /// </summary>
    bool IsRetryable { get; }

    /// <summary>
    /// Handles a failure the caller received and gives back the failure the caller returns.
    /// </summary>
    /// <typeparam name="T">The type of the result the caller returns.</typeparam>
    /// <param name="received">The failure the caller received.</param>
    /// <param name="context">What the caller adds to it.</param>
    /// <returns>
    /// The caller's result; never <see langword="null"/>. It carries the codes of <paramref name="received"/>, and these of its own:
    /// the failure for a success handed to an option, the failure for a result that is not cancelled handed to the cancelled option, and the two failures of a code no option handles.
    /// </returns>
    [ReturnsResultCodes(SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
    [ReturnsCodesOfArgument(nameof(received))]
    Result<T> Process<T>(Result received, ResultContext context);
}
