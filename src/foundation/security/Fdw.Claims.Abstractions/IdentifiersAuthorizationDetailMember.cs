using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>The RFC 9396 <c>identifiers</c> member of an authorization detail (section 2.2).</summary>
[TypeOption(typeof(AuthorizationDetailMembers), "identifiers")]
public sealed class IdentifiersAuthorizationDetailMember : AuthorizationDetailMemberBase
{
    /// <summary>Initializes a new instance of the <see cref="IdentifiersAuthorizationDetailMember"/> class.</summary>
    public IdentifiersAuthorizationDetailMember() : base("identifiers") { }

    /// <inheritdoc />
    public override IReadOnlyList<string> ValuesOf(AuthorizationDetail detail) => detail.Identifiers;
}
