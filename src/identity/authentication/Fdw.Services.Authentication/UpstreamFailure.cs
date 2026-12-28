using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Authentication;

/// <summary>
/// The failure answered when a read or a write did not give what was required.
/// </summary>
internal static class UpstreamFailure
{
    /// <summary>
    /// A failed upstream result whole, with the caller's message last (FDW-10956). An upstream success without a value has no failure of its own and is
    /// answered with the caller's message.
    /// </summary>
    /// <param name="upstream">The answer of the read or the write.</param>
    /// <param name="context">The caller's message.</param>
    /// <returns>A failed result.</returns>
    internal static IGenericResult Of(IGenericResult upstream, IGenericMessage context)
        => upstream.IsFailure ? GenericResult.Caused(upstream, context) : GenericResult.Failure(context);
}
