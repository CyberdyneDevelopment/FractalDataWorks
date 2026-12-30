using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.TokenManagers.Abstractions;

/// <summary>
/// Deny-lists access tokens: one token by its <c>jti</c> claim, or every token issued to a user up to a
/// moment.
/// </summary>
/// <remarks>
/// A direct, single-purpose store rather than a <c>TokenManagerTypes</c>-dispatched service — the
/// same shape <c>JwtIssuanceResolver</c> already uses for issuance. There is exactly one kind of
/// token this host mints (<c>JwtTokenIssuer</c>), so there is nothing to select between.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ITokenRevocationStore
{
    /// <summary>Deny-lists a token so it is rejected on every future presentation.</summary>
    /// <param name="jti">The token's <c>jti</c> claim.</param>
    /// <param name="expiresAt">When the token itself expires, for later housekeeping.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    Task<Result> Revoke(Guid jti, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends every live session of <paramref name="userId"/>: each token issued to them at or before
    /// <paramref name="revokedAt"/> is rejected on its next presentation.
    /// </summary>
    /// <param name="userId">The user, as carried in their tokens' <c>sub</c> claim.</param>
    /// <param name="revokedAt">The cut-off. A token issued after it is unaffected.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <remarks>
    /// For a change to what the user may do that their already-issued tokens would otherwise keep
    /// granting until they expire — revoking one of their roles. The framework's store also records a second ending, at the moment the
    /// first is stored, so that a credential issued while it was being written is refused too (FDW-8503): a sign-in made while a user's
    /// sign-ins are being ended may be refused, and made again.
    /// </remarks>
    Task<Result> RevokeAll(Guid userId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether a token has been revoked, either by its own <c>jti</c> or by a
    /// <see cref="RevokeAll"/> cut-off for its subject at or after the moment it was issued.
    /// </summary>
    /// <param name="jti">The token's <c>jti</c> claim.</param>
    /// <param name="userId">The token's <c>sub</c> claim.</param>
    /// <param name="issuedAt">
    /// When the credential was issued, floored to the finest precision it carries and never rounded up:
    /// a session's <c>CreatedAt</c>, or for a bearer token the instant its <c>jti</c> carries
    /// (<see cref="TokenIssueSequence.TryReadIssuedAt"/>). Never the bearer token's <c>iat</c>: it has
    /// whole seconds, so a token issued after a cut-off in the same second would read as issued before it
    /// (FDW-5655).
    /// </param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    Task<Result<bool>> IsRevoked(Guid jti, Guid userId, DateTimeOffset issuedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether a <see cref="RevokeAll"/> cut-off for <paramref name="userId"/> is at or after <paramref name="since"/>: whether
    /// the user's sign-ins were ended since that moment (FDW-8503).
    /// </summary>
    /// <param name="userId">The user, as carried in their tokens' <c>sub</c> claim.</param>
    /// <param name="since">The moment asked about, floored to the finest precision it is held with and never rounded up.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    Task<Result<bool>> EndedSince(Guid userId, DateTimeOffset since, CancellationToken cancellationToken = default);
}
