using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Services.TokenManagers.Abstractions;

/// <summary>
/// Exactly what a token is to assert.
/// </summary>
/// <remarks>
/// <para>
/// The runner builds this from a completed authentication context, so the issuer depends on nothing
/// in the authentication pipeline and the pipeline depends on nothing in issuance — only the runner
/// knows both. The alternative, handing the issuer the whole context, would have coupled the two and
/// given issuance access to state it has no business reading.
/// </para>
/// <para>
/// Note what is absent: no grant type, no credential, no redirect URI. Those describe how someone
/// authenticated, which is finished business by the time a token is minted.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
public sealed record IssuanceRequest
{
    /// <summary>Gets the principal the token names.</summary>
    public required Guid PrincipalId { get; init; }

    /// <summary>Gets the tenant the token is issued within.</summary>
    public required Guid TenantId { get; init; }

    /// <summary>Gets the audience the token is minted for.</summary>
    /// <remarks>
    /// Required, and never a wildcard. A token accepted by a service it was not minted for is the
    /// most common real-world break, and it is only preventable if issuance is specific.
    /// </remarks>
    public required string Audience { get; init; }

    /// <summary>Gets the scopes to carry.</summary>
    public required IReadOnlyList<string> Scopes { get; init; }

    /// <summary>Gets the authentication methods actually proved — RFC 8176.</summary>
    /// <remarks>Recorded by the runner from the steps that succeeded, never asserted by a step.</remarks>
    public required IReadOnlyList<string> AuthenticationMethods { get; init; }

    /// <summary>Gets the assurance level those methods amount to.</summary>
    public string? Acr { get; init; }

    /// <summary>Gets the claims to embed, keyed by type, each with every value of that type.</summary>
    /// <remarks>
    /// <para>
    /// The runner selects these, and does not forward a claim merely because an external authority
    /// asserted it. A federated provider naming a role does not thereby grant one.
    /// </para>
    /// <para>
    /// Multi-valued because the claims that matter most are: a real user token carries dozens of
    /// <c>perm</c> entries and several <c>roles</c>. A single-valued map cannot hold them, and
    /// collapsing to one value silently issues a token that verifies and then fails authorization
    /// on everything the caller can actually do.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Claims { get; init; }
        = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    /// <summary>Gets the RFC 9396 authorization details the token carries, each one detail's JSON object (FDW-9648).</summary>
    /// <remarks>
    /// <para>
    /// Apart from <see cref="Claims"/> because the token carries them as one JSON array of objects, the RFC's <c>authorization_details</c>
    /// claim, never as strings. One value per detail is the shape a principal carries them in, so a session stores and reads them back as
    /// they are. The runner checked them against what the caller is granted before this is built.
    /// </para>
    /// <para>None when the token carries no details; an assertion stored before FDW-9648 reads as none.</para>
    /// </remarks>
    public IReadOnlyList<string> AuthorizationDetails { get; init; } = [];

    /// <summary>Gets the moment the claims stop being true, or null when nothing ends them.</summary>
    /// <remarks>
    /// A token asserts its claims until it expires, so a token may not outlive them. The issuer mints
    /// an expiry no later than this (FDW-862): a role assignment that expires in ten minutes cannot be
    /// carried by a token that lives for an hour.
    /// </remarks>
    public DateTimeOffset? ValidUntil { get; init; }
}
