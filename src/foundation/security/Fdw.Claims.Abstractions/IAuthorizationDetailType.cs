using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// An RFC 9396 authorization detail type (section 2): the members its details use and require, and how a detail of it reaches a request's target.
/// </summary>
public interface IAuthorizationDetailType : ITypeOption<int, IAuthorizationDetailType>
{
    /// <summary>Gets the names, in <see cref="AuthorizationDetailMembers"/>, of the members a detail of this type may carry; any other is refused.</summary>
    IReadOnlyList<string> Uses { get; }

    /// <summary>Gets the names of the members a detail of this type must carry; each is also in <see cref="Uses"/>.</summary>
    IReadOnlyList<string> Requires { get; }

    /// <summary>Whether <paramref name="detail"/>, of this type, reaches the request target <paramref name="target"/>.</summary>
    /// <param name="detail">A detail of this type.</param>
    /// <param name="target">The value a request states it acts on.</param>
    /// <returns><see langword="true"/> when the detail grants the target.</returns>
    bool Reaches(AuthorizationDetail detail, string target);
}
