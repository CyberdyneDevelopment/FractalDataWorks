using System;

namespace Fdw.Services.Identity.Abstractions;

/// <summary>
/// What one cached token belongs to: the identity row it was issued for, at the audience and scopes asked for.
/// </summary>
/// <remarks>
/// <para>
/// The identity's own id is part of the key and its name is not, because a name is unique only within a tenant:
/// two tenants may each hold an identity called the same, with different credentials and token endpoints, and a
/// token issued for one must never be handed to the other. <see cref="Value"/> is the one member that states the
/// key; the cache stores, serves, gates and drops an entry by it and by nothing else.
/// </para>
/// <para>
/// The id comes from the identity row the caller's own session read (<see cref="IIdentityService.IdentityId"/>),
/// never from a tenant stated in a request.
/// </para>
/// </remarks>
public sealed class IdentityTokenKey
{
    /// <summary>Initializes a new instance of the <see cref="IdentityTokenKey"/> class.</summary>
    /// <param name="identityId">The id of the identity row the token is issued for. Required.</param>
    /// <param name="identityName">The identity's name, for log lines only; it is not part of the key.</param>
    /// <param name="request">The audience and scopes the token is for.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="identityId"/> is empty.</exception>
    public IdentityTokenKey(Guid identityId, string identityName, IdentityTokenRequest request)
    {
        if (identityId == Guid.Empty)
            throw new ArgumentException("A token key must carry the id of the identity row the token belongs to.", nameof(identityId));

        IdentityId = identityId;
        IdentityName = identityName;
        Request = request;
    }

    /// <summary>Gets the id of the identity row the token is issued for.</summary>
    public Guid IdentityId { get; }

    /// <summary>Gets the identity's name, for log lines; it is not part of <see cref="Value"/>.</summary>
    public string IdentityName { get; }

    /// <summary>Gets the audience and scopes the token is for.</summary>
    public IdentityTokenRequest Request { get; }

    /// <summary>Gets the key an entry is stored, served, gated and dropped by.</summary>
    public string Value => $"{IdentityId:N}|{Request.CacheKey}";
}
