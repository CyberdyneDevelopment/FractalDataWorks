using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Logging;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Sessions.Csrf;

/// <summary>
/// Accepts a cookie-authenticated write only when it passes ASP.NET Core's own antiforgery check —
/// the double-submit-cookie synchronizer pattern the framework ships and maintains, rather than a
/// hand-rolled equivalent (FDW-945).
/// </summary>
/// <remarks>
/// Unlike <see cref="OriginCheckCsrfProtection"/>, nothing here depends on a hand-maintained list of
/// trusted hostnames: <c>IAntiforgery</c> mints a token pair and verifies the caller holds both
/// halves, so there is no allowlist to drift out of date. A TypeOption is constructed parameterlessly
/// by the source-generated registration, never through DI, so <c>IAntiforgery</c> is resolved per-call
/// from <see cref="HttpContext.RequestServices"/> — the request's own DI scope — rather than
/// constructor-injected. This reads the ambient container; it does not store one, so it is not the
/// service-locator anti-pattern that rule forbids.
/// </remarks>
[TypeOption(typeof(SessionCsrfProtectionTypes), "Antiforgery")]
public sealed class AntiforgeryCsrfProtection : SessionCsrfProtectionBase, ICsrfTokenIssuer
{
    /// <summary>Initializes a new instance of the <see cref="AntiforgeryCsrfProtection"/> class.</summary>
    public AntiforgeryCsrfProtection()
        : base("Antiforgery")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61503)]
    public override Result ValidateConfiguration(ISessionAuthenticationConfiguration configuration, ILogger logger)
    {
        return configuration.AllowedOrigins is not null
            ? Failure.From(SessionLog<AntiforgeryCsrfProtection>.SessionServiceInvalid(
                logger.ForOwner<AntiforgeryCsrfProtection>(), configuration.Name, "AllowedOrigins is set, but Antiforgery checks no origin; set it only for OriginCheck"))
            : Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodes(51504, 101504)]
    public override async Task<Result> Verify(
        HttpRequest request, SessionRecord session, ISessionAuthenticationConfiguration configuration, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var antiforgery = request.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        try
        {
            await antiforgery.ValidateRequestAsync(request.HttpContext).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (AntiforgeryValidationException ex)
        {
            return Failure.From(SessionLog<AntiforgeryCsrfProtection>.CsrfRefused(
                logger.ForOwner<AntiforgeryCsrfProtection>(), Name, request.Method, request.Path, configuration.Name, ex.Message));
        }

        SessionLog<AntiforgeryCsrfProtection>.CsrfPassed(logger.ForOwner<AntiforgeryCsrfProtection>(), Name, request.Method, request.Path, configuration.Name);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodes(71501)]
    public Result<string> IssueToken(HttpContext context, Guid sessionId, ILogger logger)
    {
        var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
        var tokens = antiforgery.GetAndStoreTokens(context);
        if (tokens.RequestToken is not { } token)
            return Failure.From(SessionLog<AntiforgeryCsrfProtection>.SessionWriteFailed(logger.ForOwner<AntiforgeryCsrfProtection>(), "issue an antiforgery CSRF token"));

        SessionLog<AntiforgeryCsrfProtection>.CsrfTokenIssued(logger.ForOwner<AntiforgeryCsrfProtection>(), sessionId);
        return Result<string>.Succeeded(token);
    }
}
