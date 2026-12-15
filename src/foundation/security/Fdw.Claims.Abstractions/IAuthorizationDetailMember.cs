using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Claims.Abstractions;

/// <summary>One common member of an RFC 9396 authorization detail (section 2.2): its wire name, and how a detail answers it.</summary>
public interface IAuthorizationDetailMember : ITypeOption<int, IAuthorizationDetailMember>
{
    /// <summary>The member's values in <paramref name="detail"/>; empty when the detail does not carry it.</summary>
    /// <param name="detail">The detail.</param>
    /// <returns>The values.</returns>
    IReadOnlyList<string> ValuesOf(AuthorizationDetail detail);
}
