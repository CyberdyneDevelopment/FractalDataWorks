using Fdw.Collections.Attributes;
using Fdw.Services.Authentication.Validation;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// A bearer token this platform issued after a sign-in. It is judged by the permission check; a token a sign-in flow gave authorization details is
/// judged by them as well.
/// </summary>
[TypeOption(typeof(CredentialKinds), "LocalKey")]
public sealed class LocalKeyCredentialKind : CredentialKindBase
{
    /// <summary>Initializes a new instance of the <see cref="LocalKeyCredentialKind"/> class.</summary>
    public LocalKeyCredentialKind() : base("LocalKey", LocalKeyAuthenticationType.SchemePrefix, detailsRequired: false) { }
}
