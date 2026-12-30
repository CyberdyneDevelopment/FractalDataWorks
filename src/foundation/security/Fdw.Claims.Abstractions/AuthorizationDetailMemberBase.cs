using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// Base class for the common members of an RFC 9396 authorization detail. The member's wire name is <see cref="TypeOptionBase{TKey,T}.Name"/>.
/// </summary>
public abstract class AuthorizationDetailMemberBase : TypeOptionBase<AuthorizationDetailMemberBase>, IAuthorizationDetailMember
{
    /// <summary>Initializes a new instance of the <see cref="AuthorizationDetailMemberBase"/> class.</summary>
    /// <param name="name">The member's wire name.</param>
    protected AuthorizationDetailMemberBase(string name) : base(name) { }

    /// <inheritdoc />
    public abstract IReadOnlyList<string> ValuesOf(AuthorizationDetail detail);
}
