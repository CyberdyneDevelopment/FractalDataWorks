using FastEndpoints;
using Fdw.Collections.Attributes;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The first check every endpoint runs (FDW-9707): the route's declared permission against the token's <c>perm</c> claims, by
/// <see cref="PermissionClaimsPreProcessor"/>. Every other check comes after it, so a call without the permission is refused before anything else
/// reads its request.
/// </summary>
[TypeOption(typeof(EndpointCheckTypes), "PermissionClaims")]
public sealed class PermissionClaimsEndpointCheck : EndpointCheckTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="PermissionClaimsEndpointCheck"/> class.</summary>
    public PermissionClaimsEndpointCheck() : base("PermissionClaims", 100) { }

    /// <inheritdoc />
    public override IGlobalPreProcessor CreatePreProcessor() => new PermissionClaimsPreProcessor();
}
