using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>The RFC 9396 <c>locations</c> member of an authorization detail (section 2.2).</summary>
[TypeOption(typeof(AuthorizationDetailMembers), "locations")]
public sealed class LocationsAuthorizationDetailMember : AuthorizationDetailMemberBase
{
    /// <summary>Initializes a new instance of the <see cref="LocationsAuthorizationDetailMember"/> class.</summary>
    public LocationsAuthorizationDetailMember() : base("locations") { }

    /// <inheritdoc />
    public override IReadOnlyList<string> ValuesOf(AuthorizationDetail detail) => detail.Locations;
}
