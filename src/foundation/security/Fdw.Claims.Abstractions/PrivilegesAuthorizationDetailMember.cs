using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>The RFC 9396 <c>privileges</c> member of an authorization detail (section 2.2).</summary>
[TypeOption(typeof(AuthorizationDetailMembers), "privileges")]
public sealed class PrivilegesAuthorizationDetailMember : AuthorizationDetailMemberBase
{
    /// <summary>Initializes a new instance of the <see cref="PrivilegesAuthorizationDetailMember"/> class.</summary>
    public PrivilegesAuthorizationDetailMember() : base("privileges") { }

    /// <inheritdoc />
    public override IReadOnlyList<string> ValuesOf(AuthorizationDetail detail) => detail.Privileges;
}
