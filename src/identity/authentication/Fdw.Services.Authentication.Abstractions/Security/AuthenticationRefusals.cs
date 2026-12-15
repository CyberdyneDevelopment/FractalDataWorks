using System.Collections.Generic;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Security;

/// <summary>
/// The refusal an authentication scheme made on a request, kept on the request so the host can answer it (FDW-8861).
/// </summary>
/// <remarks>
/// A scheme that refuses a request it recognised (a session whose write failed its CSRF protection) leaves the request anonymous, and the host
/// then challenges it with a bare 401: the reason the scheme had is gone by then. The scheme records the failed result here, and the host answers
/// a challenged request that has one through the result mapper, so the status follows the refusal's own message number and the body says what the
/// scheme refused. A request no scheme refused has none, and is answered as before.
/// </remarks>
public static class AuthenticationRefusals
{
    private const string ItemKey = "Fdw.AuthenticationRefusal";

    /// <summary>Records the refusal a scheme made on this request.</summary>
    /// <param name="requestItems">The request's items (<c>HttpContext.Items</c>).</param>
    /// <param name="refusal">The failed result, with the message that says what was refused.</param>
    public static void Record(IDictionary<object, object?> requestItems, IGenericResult refusal)
        => requestItems[ItemKey] = refusal;

    /// <summary>Gets the refusal a scheme recorded on this request.</summary>
    /// <param name="requestItems">The request's items (<c>HttpContext.Items</c>).</param>
    /// <returns>The recorded failed result; null when no scheme refused this request.</returns>
    public static IGenericResult? Recorded(IDictionary<object, object?> requestItems)
        => requestItems.TryGetValue(ItemKey, out var refusal) ? refusal as IGenericResult : null;
}
