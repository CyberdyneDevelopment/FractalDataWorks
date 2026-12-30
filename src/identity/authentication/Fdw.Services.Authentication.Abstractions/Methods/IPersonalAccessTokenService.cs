using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>
/// Manages the lifecycle of Personal Access Tokens (PATs) for long-lived programmatic authentication.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPersonalAccessTokenService
{
    /// <summary>
    /// Creates a new Personal Access Token for the specified user.
    /// The raw token value is returned only in this response and is never stored in plain text.
    /// </summary>
    /// <param name="userId">The ID of the user who owns the token.</param>
    /// <param name="label">A user-assigned label to identify the token.</param>
    /// <param name="expiresAt">Optional UTC expiration date. Pass <c>null</c> for a non-expiring token.</param>
    /// <param name="statesAuthorizationDetails">
    /// Whether the key was created with RFC 9396 authorization details (FDW-9649). Stored on the key row, so a key that states details whose row
    /// of details is missing is refused, never read as stating none.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<PersonalAccessTokenCreatedResult>> CreateToken(
        Guid userId,
        string label,
        DateTime? expiresAt,
        bool statesAuthorizationDetails,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a raw Personal Access Token and returns the associated user ID if valid.
    /// Updates the last-used timestamp on success.
    /// </summary>
    /// <param name="rawToken">The raw PAT value from the Authorization header.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<PersonalAccessTokenValidationResult>> ValidateToken(
        string rawToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a raw token is in this service's personal access token format (FDW-8372): the form its tokens are generated with. Every
    /// token it ever minted has it, whatever its prefix and environment settings were then, so a change of either refuses no token.
    /// </summary>
    /// <param name="rawToken">The token as presented.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the token is a personal access token of this service; a failure when its format cannot be read.</returns>
    Task<Result<bool>> IsPersonalAccessToken(
        string rawToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns all non-revoked tokens for the specified user (summary view only — no raw values).
    /// </summary>
    /// <param name="userId">The ID of the user whose tokens to list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<IReadOnlyList<PersonalAccessTokenSummary>>> ListTokens(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes a single token by ID. The token must belong to the specified user.
    /// </summary>
    /// <param name="userId">The ID of the user who owns the token.</param>
    /// <param name="tokenId">The ID of the token to revoke.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result> RevokeToken(
        Guid userId,
        Guid tokenId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes all tokens for the specified user (e.g. on password change or account lock).
    /// </summary>
    /// <param name="userId">The ID of the user whose tokens to revoke.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result> RevokeAllTokens(
        Guid userId,
        CancellationToken cancellationToken = default);
}
