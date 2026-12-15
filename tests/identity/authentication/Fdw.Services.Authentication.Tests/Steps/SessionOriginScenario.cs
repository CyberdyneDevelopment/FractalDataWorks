using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Sessions;
using Fdw.Services.Authentication.Validation;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// What one scenario of SessionOriginRefusal.feature holds (FDW-8861): the Session service's listed origin, the browser's session, and what the
/// real session handler made of a write: its result, the refusal it recorded on the request, and the answer the host's result mapper gives it.
/// The session store and the deny-list behind the handler are stand-ins.
/// </summary>
internal sealed class SessionOriginScenario
{
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid TenantId = Guid.CreateVersion7();
    private static readonly Guid SessionId = Guid.CreateVersion7();

    /// <summary>Gets or sets the origins the Session service lists.</summary>
    public string AllowedOrigins { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the browser sends the session cookie.</summary>
    public bool HoldsCookie { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the store holds the session the cookie names.</summary>
    public bool StoreHoldsSession { get; set; } = true;

    /// <summary>Gets the user the session belongs to.</summary>
    public static Guid User => UserId;

    /// <summary>Gets what the handler answered.</summary>
    public AuthenticateResult? Result { get; private set; }

    /// <summary>Gets the refusal the handler recorded on the request; null when it recorded none.</summary>
    public IGenericResult? Refusal { get; private set; }

    /// <summary>Gets the status the host's result mapper gives the recorded refusal.</summary>
    public int Status { get; private set; }

    /// <summary>Gets the problem body the host's result mapper gives the recorded refusal.</summary>
    public ProblemDetails? Problem { get; private set; }

    /// <summary>Sends a write to the handler, with <paramref name="origin"/> as its Origin when it is not null, and maps the refusal it recorded as the host does.</summary>
    /// <param name="origin">The Origin header; null sends none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the write is answered.</returns>
    public async Task Write(string? origin, CancellationToken cancellationToken)
    {
        var configuration = new Mock<IAuthenticationServiceConfigurationProvider>();
        configuration.Setup(p => p.Get("ConsoleSession", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IAuthenticationServiceImplementationConfiguration>.Success(new SessionAuthenticationConfiguration
            {
                Name = "ConsoleSession",
                CookieName = "fdw_session",
                SameSite = "Strict",
                CsrfProtection = "OriginCheck",
                AllowedOrigins = AllowedOrigins,
            }));

        var sessions = new Mock<ISessionStore>();
        sessions.Setup(s => s.Use("raw-session-id", "ConsoleSession", It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoreHoldsSession ? Live() : GenericResult<SessionRecord>.Failure(new GenericMessage("not live")));
        var revocations = new Mock<ITokenRevocationStore>();
        revocations.Setup(r => r.IsRevoked(SessionId, UserId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Success(false));

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Patch;
        context.Request.Path = "/api/v1/datasets/AfcPlayers/convert";
        if (HoldsCookie)
            context.Request.Headers.Cookie = "fdw_session=raw-session-id";
        if (origin is not null)
            context.Request.Headers.Origin = origin;

        var handler = new SessionAuthenticationHandler(configuration.Object, new SessionAuthenticator(sessions.Object, revocations.Object));
        await handler.InitializeAsync(
            new AuthenticationScheme(SessionAuthenticationType.SchemeNameFor("ConsoleSession"), null, typeof(SessionAuthenticationHandler)), context);
        Result = await handler.AuthenticateAsync();

        Refusal = AuthenticationRefusals.Recorded(context.Items);
        if (Refusal is not null)
            (Status, Problem) = ResultHttpStatusMapper.Map(Refusal, context);
    }

    private static IGenericResult<SessionRecord> Live()
        => GenericResult<SessionRecord>.Success(new SessionRecord
        {
            Id = SessionId,
            ServiceName = "ConsoleSession",
            UserId = UserId,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            AbsoluteExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            Assertion = new IssuanceRequest
            {
                PrincipalId = UserId,
                TenantId = TenantId,
                Audience = "reference-api",
                Scopes = [],
                AuthenticationMethods = ["pwd"],
                Claims = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    [ClaimDefinitions.perm.Name] = ["datasets:write"],
                },
            },
        });
}
