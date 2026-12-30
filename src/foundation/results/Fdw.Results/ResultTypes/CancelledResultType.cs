using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// The option for the cancelled code, 10010: it passes a cancelled result up as a cancelled result of the caller's type (FDW-6060).
/// </summary>
/// <remarks>
/// Why an option of its own and not a band: band 1 holds other things (a Debug "sign-ins listed" line carries 10010 in one domain; pipelines
/// uses 10992, 10993 and 10997 for cancel messages), and none of them is a result to pass up. The code is the key, and a result is cancelled
/// by its status, never by a message's number.
/// </remarks>
[TypeOption(typeof(ResultTypes), "Cancelled", RestrictToCurrentCompilation = true)]
[ResultCodeOption(CancelledResult.ResultCode)]
[ExcludeFromCodeCoverage]
public sealed class CancelledResultType : ResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="CancelledResultType"/> class.</summary>
    public CancelledResultType()
        : base(CancelledResult.ResultCode, "Cancelled")
    {
    }

    /// <inheritdoc/>
    /// <remarks>499, the caller went away; band 1's category is Success, 200, so the answer is the cancelled definition's own.</remarks>
    public override int HttpStatus => CancelledResult.HttpStatus;

    /// <inheritdoc/>
    public override string ClientMessage => CancelledResult.ClientMessage;

    /// <inheritdoc/>
    /// <remarks>None: the caller cancelled, and there is nothing for it to do about its own cancel.</remarks>
    public override string? ClientAction => null;

    /// <inheritdoc/>
    /// <remarks>The cancelled code's own flag: a cancel is not retried.</remarks>
    public override bool IsRetryable => ResultsResultCodes.ByName("Cancelled").IsRetryable;

    /// <summary>
    /// Passes the received cancel up as the caller's type, with its messages, code and details, then the caller's details and message. It
    /// stays cancelled: it is not turned into a failure.
    /// </summary>
    /// <remarks>
    /// A result that is not cancelled is not a cancel to pass up: it is the failure <see cref="NotACancelledResult"/> names, so the caller
    /// learns it looked the option up with a number that is not its result's.
    /// </remarks>
    /// <inheritdoc/>
    [ReturnsResultCodes(NotACancelledResult.ResultCode)]
    public override Result<T> Process<T>(Result received, ResultContext context)
    {
        if (!received.IsCancelled)
        {
            return Failure.From(NotACancelledResult.Message(received.Case.StatusName));
        }

        var withDetails = context.Details is null ? received : received.WithDetails(context.Details);
        return (context.Message is null ? withDetails : withDetails.Caused(context.Message)).PassUp<T>();
    }
}
