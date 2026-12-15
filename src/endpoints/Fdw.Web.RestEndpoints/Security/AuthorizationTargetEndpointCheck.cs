using FastEndpoints;
using Fdw.Collections.Attributes;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The second check every endpoint runs (FDW-9707): the targets a request declares against the token's RFC 9396 <c>authorization_details</c>, by
/// <see cref="AuthorizationTargetPreProcessor"/> (FDW-9650). It needs the permission held, so it comes after <see cref="PermissionClaimsEndpointCheck"/>.
/// </summary>
[TypeOption(typeof(EndpointCheckTypes), "AuthorizationTarget")]
public sealed class AuthorizationTargetEndpointCheck : EndpointCheckTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="AuthorizationTargetEndpointCheck"/> class.</summary>
    public AuthorizationTargetEndpointCheck() : base("AuthorizationTarget", 200) { }

    /// <inheritdoc />
    public override IGlobalPreProcessor CreatePreProcessor() => new AuthorizationTargetPreProcessor();
}
