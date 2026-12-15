using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// The common members of an RFC 9396 authorization detail (section 2.2): locations, actions, datatypes, identifiers and privileges. A detail type
/// states by name which of them it uses and requires.
/// </summary>
[TypeCollection(typeof(AuthorizationDetailMemberBase), typeof(IAuthorizationDetailMember), typeof(AuthorizationDetailMembers))]
public abstract partial class AuthorizationDetailMembers : TypeCollectionBase<AuthorizationDetailMemberBase, IAuthorizationDetailMember>
{
}
