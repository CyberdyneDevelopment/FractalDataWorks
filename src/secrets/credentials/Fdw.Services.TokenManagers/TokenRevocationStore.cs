using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.TokenManagers.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.TokenManagers;

/// <summary>
/// Writes and checks <c>auth.RevokedAccessToken</c> and <c>auth.UserTokenRevocation</c> (AuthDb) directly through
/// the configuration gateway for <see cref="TokenManagerTypes.RevocationConnection"/> — no <c>TokenManagerTypes</c>
/// dispatch, matching how <see cref="JwtIssuanceResolver"/> already bypasses it for issuance.
/// </summary>
/// <remarks>
/// AuthDb is a connection the host declares in its <c>configurationSchema.json</c>, so it is reached only through
/// its configuration gateway: no ConfigurationDb row names it, and no data route a user can call resolves it.
/// </remarks>
internal sealed class TokenRevocationStore : ITokenRevocationStore
{
    private const string PathName = "auth";
    private const string TokenContainerName = "RevokedAccessToken";
    private const string UserContainerName = "UserTokenRevocation";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IAuthenticationContextAccessor _authContextAccessor;

    private readonly ILogger<TokenRevocationStore> _logger;

    /// <summary>Initializes a new instance of the <see cref="TokenRevocationStore"/> class.</summary>
    /// <param name="gateways">Holds the gateway for the host-declared AuthDb connection, the only path to the revocation tables (FDW-1084).</param>
    /// <param name="authContextAccessor">
    /// Required. Every read and write here runs under <see cref="SystemAuthenticationContextScope"/>,
    /// because the revocation tables are System-owned. It was optional once, and without it every
    /// operation ran as whoever called and failed to resolve AuthDb.
    /// </param>
    /// <param name="logger">The logger.</param>
    public TokenRevocationStore(
        IConfigurationGatewayProvider gateways,
        IAuthenticationContextAccessor authContextAccessor,
        ILogger<TokenRevocationStore>? logger = null)
    {
        _gateways = gateways;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<TokenRevocationStore>.Instance;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Runs under <see cref="SystemAuthenticationContextScope"/>, like <see cref="IsRevoked"/>. The
    /// revocation tables and the AuthDb connection that reaches them are platform rows owned by the
    /// System tenant, so no caller's own context can resolve them: a Global-tenant admin cannot, and a
    /// tenant user logging out cannot either. Run as the caller, the write failed on "Configuration not
    /// found" for the AuthDb connection and nothing was revoked (FDW-875, found live 2026-09-23).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Revoke(
        Guid jti, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var call = Insert.Into<RevokedAccessTokenEntry>(TokenContainerName)
            .DataStore(TokenManagerTypes.RevocationConnection)
            .Path(PathName)
            .Value(new RevokedAccessTokenEntry { Jti = jti, ExpiresAt = expiresAt });

        var result = await _gateways.Execute<int>(TokenManagerTypes.RevocationConnection, call, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (result.IsCancelled)
            return result.WithoutValue();

        if (result.IsFailure)
            return result.Caused(RevocationLog<TokenRevocationStore>.RevokeFailed(_logger, jti)).WithoutValue();

        RevocationLog<TokenRevocationStore>.Revoked(_logger, jti);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// Runs under <see cref="SystemAuthenticationContextScope"/> for the same reason as
    /// <see cref="Revoke"/>: the row lands in a System-owned table whatever tenant the caller acts in.
    /// </para>
    /// <para>
    /// Two cut-offs are written: the one asked for, and then one at the moment the first is stored (FDW-8503). A cut-off states a moment
    /// earlier than the one its row can first be read. A sign-in that asked <see cref="EndedSince"/> in between was told nothing had
    /// ended, and its credential may be later than the first cut-off. The second is later than that credential, so it is refused when it
    /// is used.
    /// </para>
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RevokeAll(
        Guid userId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default)
    {
        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var asked = await CutOff(userId, revokedAt, cancellationToken).ConfigureAwait(false);
        if (!asked.IsSuccess)
            return asked;

        // After the first by at least a tick: the pair of user and moment is the table's key, so the same instant could not be stored twice.
        var stored = DateTimeOffset.UtcNow;
        return await CutOff(userId, stored > revokedAt ? stored : revokedAt.AddTicks(1), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Runs under <see cref="SystemAuthenticationContextScope"/> when an accessor is available: this
    /// is called from inside <c>LocalKeyAuthenticationHandler.AuthenticateAsync</c>, deciding whether
    /// the very token being authenticated is still good — which runs during <c>UseAuthentication()</c>,
    /// before <c>RequestContextMiddleware</c> has turned that principal into the ambient tenant/RLS
    /// context later stages read. With no ambient context yet, the read opened as the deny principal
    /// and <c>data.DataPath</c>/<c>data.DataContainer</c> resolved zero rows for AuthDb even though the
    /// registration was correct and globally-scoped (<c>TenantId IS NULL</c>) — the same bootstrap gap
    /// <see cref="SystemAuthenticationContextScope"/> already covers for host startup, here at
    /// per-request granularity instead.
    /// <para>
    /// A user cut-off rejects a token when any row for its subject is at or after its issued-at. That
    /// comparison is exact only when the presenter passes the issue instant at the finest precision the
    /// credential carries: a session its <c>CreatedAt</c>, a bearer token the instant its <c>jti</c>
    /// carries (<see cref="TokenIssueSequence"/>, milliseconds). It once received the bearer token's
    /// <c>iat</c>, whole seconds, and refused every token issued after a cut-off in the same second
    /// (FDW-5655). Only a token issued in the same unit of its precision as the cut-off is still
    /// refused, since nothing in it says which came first.
    /// </para>
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> IsRevoked(
        Guid jti, Guid userId, DateTimeOffset issuedAt, CancellationToken cancellationToken = default)
    {
        RevocationLog<TokenRevocationStore>.Checking(_logger, jti);

        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var tokenCall = Query.From<RevokedAccessTokenEntry>(TokenManagerTypes.RevocationConnection, PathName, TokenContainerName)
            .Where(r => r.Jti).Equal(jti)
            .Build();

        var tokenResult = await _gateways.Execute<IEnumerable<RevokedAccessTokenEntry>>(TokenManagerTypes.RevocationConnection, tokenCall, cancellationToken)
            .ConfigureAwait(false);
        if (!tokenResult.HasSucceeded(out var token))
            return tokenResult.Caused(RevocationLog<TokenRevocationStore>.CheckFailed(_logger, jti)).WithoutValue().PassUp<bool>();

        if (token!.Any())
        {
            RevocationLog<TokenRevocationStore>.PresentedRevoked(_logger, jti);
            return Result<bool>.Succeeded(true);
        }

        var ended = await CutOffsSince(userId, issuedAt, cancellationToken).ConfigureAwait(false);
        if (!ended.HasSucceeded(out var endedValue))
            return ended.Caused(RevocationLog<TokenRevocationStore>.CheckFailed(_logger, jti)).WithoutValue().PassUp<bool>();

        if (endedValue)
        {
            RevocationLog<TokenRevocationStore>.PresentedUserRevoked(_logger, jti, userId);
            return Result<bool>.Succeeded(true);
        }

        return Result<bool>.Succeeded(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// One query, under <see cref="SystemAuthenticationContextScope"/> like <see cref="IsRevoked"/>: whoever issues a credential asks
    /// before its caller is a principal.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> EndedSince(Guid userId, DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var ended = await CutOffsSince(userId, since, cancellationToken).ConfigureAwait(false);
        return !ended.HasSucceeded(out _)
            ? ended.Caused(RevocationLog<TokenRevocationStore>.EndedCheckFailed(_logger, userId)).WithoutValue().PassUp<bool>()
            : ended;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CutOff(Guid userId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var call = Insert.Into<UserTokenRevocationEntry>(UserContainerName)
            .DataStore(TokenManagerTypes.RevocationConnection)
            .Path(PathName)
            .Value(new UserTokenRevocationEntry { UserId = userId, RevokedAt = revokedAt });

        var result = await _gateways.Execute<int>(TokenManagerTypes.RevocationConnection, call, cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out _))
            return result.Caused(RevocationLog<TokenRevocationStore>.UserRevokeFailed(_logger, userId)).WithoutValue();

        RevocationLog<TokenRevocationStore>.UserRevoked(_logger, userId, revokedAt);
        return Result.Succeeded();
    }

    // Whether a user-wide cut-off at or after the moment is recorded; the failure is the gateway's own.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> CutOffsSince(Guid userId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var call = Query.From<UserTokenRevocationEntry>(TokenManagerTypes.RevocationConnection, PathName, UserContainerName)
            .Where(r => r.UserId).Equal(userId)
            .Where(r => r.RevokedAt).GreaterThanOrEqual(since)
            .Build();

        var result = await _gateways.Execute<IEnumerable<UserTokenRevocationEntry>>(TokenManagerTypes.RevocationConnection, call, cancellationToken)
            .ConfigureAwait(false);
        return !result.HasSucceeded(out var resultValue)
            ? result.PassUp<bool>()
            : Result<bool>.Succeeded(resultValue!.Any());
    }
}
