using Fdw.Collections.Attributes;
using Fdw.Services.Authentication.Validation;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// A signed-in person's session. A person holds permissions through their roles, so the permission check judges their requests; a session that a
/// sign-in flow gave authorization details is judged by them as well.
/// </summary>
[TypeOption(typeof(CredentialKinds), "Session")]
public sealed class SessionCredentialKind : CredentialKindBase
{
    /// <summary>Initializes a new instance of the <see cref="SessionCredentialKind"/> class.</summary>
    public SessionCredentialKind() : base("Session", SessionAuthenticationType.SchemePrefix, detailsRequired: false) { }
}
