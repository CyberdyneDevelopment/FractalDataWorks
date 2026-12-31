using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Authorization;

/// <summary>
/// The failure an authorization service answers when a read or write it made did not give it what it needed.
/// </summary>
internal static class UpstreamFailure
{
    /// <summary>
    /// A failed upstream result is answered whole, with the service's message after its messages, so the upstream's own code and category say what
    /// failed (FDW-8484). An upstream success that carried no value has no failure of its own, and is answered with the service's message.
    /// </summary>
    /// <param name="upstream">What the read or write answered.</param>
    /// <param name="context">The service's message, which says what it was doing.</param>
    /// <returns>A failed result.</returns>
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(upstream), nameof(context))]
    internal static Result Of(Result upstream, IGenericMessage context)
        => !upstream.IsSuccess ? upstream.Caused(context) : Failure.From(context);
}
