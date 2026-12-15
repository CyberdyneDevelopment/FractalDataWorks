using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>The RFC 9396 <c>actions</c> member of an authorization detail (section 2.2).</summary>
[TypeOption(typeof(AuthorizationDetailMembers), "actions")]
public sealed class ActionsAuthorizationDetailMember : AuthorizationDetailMemberBase
{
    /// <summary>Initializes a new instance of the <see cref="ActionsAuthorizationDetailMember"/> class.</summary>
    public ActionsAuthorizationDetailMember() : base("actions") { }

    /// <inheritdoc />
    public override IReadOnlyList<string> ValuesOf(AuthorizationDetail detail) => detail.Actions;
}
