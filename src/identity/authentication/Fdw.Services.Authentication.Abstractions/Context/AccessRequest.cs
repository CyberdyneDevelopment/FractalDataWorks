using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Claims.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Context;

/// <summary>
/// What a sign-in asks the token to be for (FDW-9648): the RFC 8707 <c>resource</c> values and the RFC 9396 <c>authorization_details</c>. A
/// transport reads them from its request and hands them to the runner; the runner checks them against what the caller is granted.
/// </summary>
/// <remarks>
/// Nothing asked is the RFC's own meaning, not a default: with no resource the token is for the audience the flow mints for, and with no
/// details it carries every detail the caller is granted.
/// </remarks>
[ExcludeFromCodeCoverage]
public sealed record AccessRequest
{
    /// <summary>Gets a request that asks for nothing narrower than the caller is granted.</summary>
    public static AccessRequest None { get; } = new() { Resources = [], AuthorizationDetails = [] };

    /// <summary>Gets the RFC 8707 <c>resource</c> values asked for; each must be an audience the flow mints for, and the token's <c>aud</c> is it.</summary>
    public required IReadOnlyList<string> Resources { get; init; }

    /// <summary>Gets the RFC 9396 authorization details asked for; each must be covered by a detail the caller is granted.</summary>
    public required IReadOnlyList<AuthorizationDetail> AuthorizationDetails { get; init; }
}
