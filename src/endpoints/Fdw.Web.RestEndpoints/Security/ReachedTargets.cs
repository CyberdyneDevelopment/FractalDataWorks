using System.Collections.Generic;
using Microsoft.AspNetCore.Http;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The one reader of what the target check reached (FDW-9790). <see cref="AuthorizationTargetPreProcessor"/> keeps each declared target it let
/// through on the request; a handler, or a host check ordered after FDW's, reads that list here and never looks the grants up a second time.
/// </summary>
/// <remarks>
/// The list is kept only when details were consulted. A request that declares no target, a request whose every declared target is optional and
/// empty, and a person judged by the permission check alone (a token of a kind whose details are optional, carrying none; see
/// <see cref="CredentialKinds"/>) keep nothing: <see cref="Of"/> is then empty and <see cref="Consulted"/> is false. A refused call never reaches
/// its handler, so a handler never sees a target that was not reached.
/// </remarks>
public static class ReachedTargets
{
    // The request's Items key: the type itself, which no other code uses as a key.
    private static readonly object Key = typeof(ReachedTargets);

    /// <summary>The declared targets the check let through, in the order the request declares them; empty when the check consulted no detail.</summary>
    /// <param name="http">The request.</param>
    public static IReadOnlyList<ReachedTarget> Of(HttpContext http)
        => http.Items.TryGetValue(Key, out var kept) && kept is IReadOnlyList<ReachedTarget> reached ? reached : [];

    /// <summary>Whether the check consulted the token's details for this request. False for a person judged by the permission check alone.</summary>
    /// <param name="http">The request.</param>
    public static bool Consulted(HttpContext http) => http.Items.ContainsKey(Key);

    // Called by the target check once every declared target is reached.
    internal static void Keep(HttpContext http, IReadOnlyList<ReachedTarget> reached) => http.Items[Key] = reached;
}
