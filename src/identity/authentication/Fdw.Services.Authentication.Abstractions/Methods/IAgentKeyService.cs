using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>
/// Manages the lifecycle of agent keys — API keys that grant AI agents (Claude, OpenAI, etc.)
/// access to WebMCP endpoints, bound to a specific user identity for RBAC.
/// The raw key value is returned only at creation time and is never stored in plain text.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAgentKeyService
{
    /// <summary>
    /// Creates a new agent key for the specified user.
    /// The raw key value is returned only in this response.
    /// </summary>
    /// <param name="userId">The ID of the user the agent acts on behalf of.</param>
    /// <param name="userName">The display name of the owning user.</param>
    /// <param name="label">A human-readable label to identify the key.</param>
    /// <param name="expiresAt">Optional UTC expiration date. Pass <c>null</c> for a non-expiring key.</param>
    /// <param name="statesAuthorizationDetails">
    /// Whether the key was created with RFC 9396 authorization details (FDW-9649). Stored on the key row, so a key that states details whose row
    /// of details is missing is refused, never read as stating none.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<AgentKeyCreatedResult>> CreateKey(
        Guid userId,
        string userName,
        string label,
        DateTime? expiresAt,
        bool statesAuthorizationDetails,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a presented raw agent key and resolves the user the agent acts on behalf of.
    /// </summary>
    /// <remarks>
    /// Without this, a key can be minted and listed but can never authenticate — the agent_key
    /// grant has no edge to call.
    /// </remarks>
    /// <param name="rawKey">The raw key presented by the caller.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<AgentKeyValidationResult>> ValidateKey(
        string rawKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reports whether a presented raw credential is an agent key, by the format this service mints.
    /// </summary>
    /// <remarks>
    /// The format — the configured credential prefix followed by <c>agent_</c> — belongs to the service
    /// that mints the key, so the authentication handler asks here instead of knowing the prefix itself.
    /// A failure means the format could not be read; the caller refuses the credential.
    /// </remarks>
    /// <param name="rawKey">The raw credential presented by the caller.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the credential has the agent-key format; false when it does not.</returns>
    Task<Result<bool>> IsAgentKey(
        string rawKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns all active agent keys for the specified user (summary view only — no raw values).
    /// </summary>
    /// <param name="userId">The ID of the user whose keys to list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<IReadOnlyList<AgentKeySummary>>> ListKeys(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes (deactivates) a single agent key by ID. The key must belong to the specified user.
    /// </summary>
    /// <param name="userId">The ID of the user who owns the key.</param>
    /// <param name="keyId">The ID of the key to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result> DeleteKey(
        Guid userId,
        Guid keyId,
        CancellationToken cancellationToken = default);
}
