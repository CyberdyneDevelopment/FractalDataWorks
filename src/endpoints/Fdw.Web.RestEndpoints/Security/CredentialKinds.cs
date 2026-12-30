using System;
using System.Linq;
using System.Security.Claims;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The kinds of credential a request can arrive with (FDW-9787): an API key, a session, and the two bearer tokens (a token this platform issued, a
/// token a foreign authority issued). Each states the start of the authentication type its identities carry and whether it must carry RFC 9396
/// <c>authorization_details</c> to reach a declared target. A host adds a kind of its own as another option of this collection, in its own assembly.
/// </summary>
[TypeCollection(typeof(CredentialKindBase), typeof(ICredentialKind), typeof(CredentialKinds))]
public abstract partial class CredentialKinds : TypeCollectionBase<CredentialKindBase, ICredentialKind>
{
    /// <summary>Gets the kind of credential a principal came from, read from the authentication type of its identities.</summary>
    /// <param name="principal">The request's principal.</param>
    /// <returns>The kind whose scheme prefix starts the authentication type of one of the principal's identities, or <c>NotFound</c> when none does: a credential of a kind FDW does not know is refused, never assumed to be one that is.</returns>
    public static ICredentialKind Of(ClaimsPrincipal principal)
    {
        foreach (var type in principal.Identities.Select(identity => identity.AuthenticationType).OfType<string>())
        {
            foreach (var kind in All())
            {
                if (type.StartsWith(kind.SchemePrefix, StringComparison.Ordinal))
                {
                    return kind;
                }
            }
        }

        return NotFound;
    }
}
