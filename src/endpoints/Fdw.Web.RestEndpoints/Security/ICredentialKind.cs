using Fdw.Collections;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// A kind of credential a request can arrive with (FDW-9787): how its principal is recognised and how the target check judges its requests. FDW
/// declares its own in <see cref="CredentialKinds"/>; a host adds its own as another option of that collection.
/// </summary>
public interface ICredentialKind : ITypeOption<int, ICredentialKind>
{
    /// <summary>
    /// Gets the start of the authentication type of this kind's identities. Every scheme names its identity after itself, so the type of a request's
    /// identity says which kind of credential it came from.
    /// </summary>
    string SchemePrefix { get; }

    /// <summary>
    /// Gets whether a credential of this kind must carry RFC 9396 <c>authorization_details</c> to reach a declared target. True: a request with none
    /// is refused. False: a request with none is judged by the permission check alone, and a request with some is judged by them.
    /// </summary>
    bool DetailsRequired { get; }
}
