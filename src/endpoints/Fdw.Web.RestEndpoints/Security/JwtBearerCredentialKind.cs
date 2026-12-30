using Fdw.Collections.Attributes;
using Fdw.Services.Authentication.Validation;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// A bearer token a foreign authority issued. The permission check judges it, by the roles its entry declares; it carries authorization details only
/// when its entry accepts that claim, and then they judge it as well.
/// </summary>
[TypeOption(typeof(CredentialKinds), "JwtBearer")]
public sealed class JwtBearerCredentialKind : CredentialKindBase
{
    /// <summary>Initializes a new instance of the <see cref="JwtBearerCredentialKind"/> class.</summary>
    public JwtBearerCredentialKind() : base("JwtBearer", JwtBearerAuthenticationType.SchemePrefix, detailsRequired: false) { }
}
