using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Sessions;

/// <summary>
/// The one place a session id becomes a principal: used through the store, checked against the
/// user-wide revocations, and built from the claims baked at sign-in.
/// </summary>
/// <remarks>
/// The Session scheme calls it for a cookie and a SQL Server connection calls it for each batch, so a
/// session revoked, expired or idle past its timeout ends for both the same way.
/// </remarks>
internal sealed class SessionAuthenticator : ISessionAuthenticator
{
    private readonly ISessionStore _sessions;
    private readonly ITokenRevocationStore _revocations;
    private readonly ILogger<SessionAuthenticator> _log;

    /// <summary>Initializes a new instance of the <see cref="SessionAuthenticator"/> class.</summary>
    /// <param name="sessions">Resolves the presented session.</param>
    /// <param name="revocations">This host's deny-list; its user-wide revocations end sessions too.</param>
    /// <param name="logger">The logger for refusals.</param>
    public SessionAuthenticator(
        ISessionStore sessions,
        ITokenRevocationStore revocations,
        ILogger<SessionAuthenticator>? logger = null)
    {
        _sessions = sessions;
        _revocations = revocations;
        _log = logger ?? NullLogger<SessionAuthenticator>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AuthenticatedSession>> Authenticate(
        string sessionId, string serviceName, string authenticationType, CancellationToken cancellationToken = default)
    {
        var used = await _sessions.Use(sessionId, serviceName, cancellationToken).ConfigureAwait(false);
        return await Principal(used, serviceName, authenticationType, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AuthenticatedSession>> Check(
        string sessionId, string serviceName, string authenticationType, CancellationToken cancellationToken = default)
    {
        var read = await _sessions.Check(sessionId, serviceName, cancellationToken).ConfigureAwait(false);
        return await Principal(read, serviceName, authenticationType, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AuthenticatedSession>> Principal(
        Result<SessionRecord> live, string serviceName, string authenticationType, CancellationToken cancellationToken)
    {
        if (!live.HasSucceeded(out var liveValue))
            return live.PassUp<AuthenticatedSession>();

        if (liveValue is not { } session)
            return Failure.From(SessionLog<SessionAuthenticator>.SessionReadReturnedNoValue(_log, serviceName));

        // The user-wide revocation that ends a user's bearer tokens ends their sessions too: a session
        // began at its CreatedAt exactly as a token was issued at its iat.
        var revoked = await _revocations
            .IsRevoked(session.Id, session.UserId, session.CreatedAt, cancellationToken)
            .ConfigureAwait(false);
        if (!revoked.HasSucceeded(out var revokedValue))
            return revoked.PassUp<AuthenticatedSession>();

        if (revokedValue)
            return Failure.From(SessionLog<SessionAuthenticator>.SessionUserRevoked(_log, session.Id, serviceName, session.UserId));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            SessionPrincipal.Claims(session), authenticationType, ClaimDefinitions.sub.Name, ClaimDefinitions.roles.Name));

        return Result<AuthenticatedSession>.Succeeded(new AuthenticatedSession(session, principal));
    }
}
