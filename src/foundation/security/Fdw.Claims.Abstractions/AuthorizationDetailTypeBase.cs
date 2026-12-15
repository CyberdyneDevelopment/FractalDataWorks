using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// Base class for RFC 9396 authorization detail types. The type's wire name (<c>type</c>) is <see cref="TypeOptionBase{TKey,T}.Name"/>; the members
/// it uses and requires, by their names in <see cref="AuthorizationDetailMembers"/>, are set in the constructor so the TypeCollection source generator
/// can read them without instantiation.
/// </summary>
public abstract class AuthorizationDetailTypeBase : TypeOptionBase<AuthorizationDetailTypeBase>, IAuthorizationDetailType
{
    /// <summary>Initializes a new instance of the <see cref="AuthorizationDetailTypeBase"/> class.</summary>
    /// <param name="name">The type's wire name.</param>
    /// <param name="uses">The names of the members its details may carry.</param>
    /// <param name="requires">The names of the members its details must carry; each is also in <paramref name="uses"/>.</param>
    protected AuthorizationDetailTypeBase(string name, string[] uses, string[] requires)
        : base(name)
    {
        Uses = uses;
        Requires = requires;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Uses { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Requires { get; }

    /// <inheritdoc />
    public abstract bool Reaches(AuthorizationDetail detail, string target);
}
