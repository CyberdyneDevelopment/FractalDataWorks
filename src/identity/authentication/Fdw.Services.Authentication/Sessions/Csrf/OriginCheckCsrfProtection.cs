using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Sessions.Csrf;

/// <summary>
/// Accepts a cookie-authenticated write only when its <c>Origin</c> is one the Session service lists.
/// </summary>
/// <remarks>
/// A browser sets <c>Origin</c> on every cross-origin request and on every same-origin request that
/// is not a GET or HEAD, and script cannot change it. Another site riding the cookie therefore
/// arrives naming itself. A write with no <c>Origin</c> is refused rather than waved through: a
/// browser app always sends one, and treating its absence as consent is the gap this closes.
/// </remarks>
[TypeOption(typeof(SessionCsrfProtectionTypes), "OriginCheck")]
public sealed class OriginCheckCsrfProtection : SessionCsrfProtectionBase
{
    /// <summary>Initializes a new instance of the <see cref="OriginCheckCsrfProtection"/> class.</summary>
    public OriginCheckCsrfProtection()
        : base("OriginCheck")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61503)]
    public override Result ValidateConfiguration(ISessionAuthenticationConfiguration configuration, ILogger logger)
    {
        if (configuration.CsrfHeaderName is not null)
            return Failure.From(SessionLog<OriginCheckCsrfProtection>.SessionServiceInvalid(
                logger.ForOwner<OriginCheckCsrfProtection>(), configuration.Name, "CsrfHeaderName is set, but OriginCheck reads no header; set it only for SynchronizerToken"));

        if (configuration.AllowedOrigins is not { } allowed || Origins(allowed) is not { Length: > 0 } origins)
            return Failure.From(SessionLog<OriginCheckCsrfProtection>.SessionServiceInvalid(
                logger.ForOwner<OriginCheckCsrfProtection>(), configuration.Name, "OriginCheck lists no AllowedOrigins; name every origin the browser app is served from"));

        // An origin is scheme, host and optional port -- no path, no trailing slash. Anything else
        // can never equal what a browser sends, so the row would refuse every write it meant to allow.
        var malformed = origins.FirstOrDefault(o =>
            !Uri.TryCreate(o, UriKind.Absolute, out var uri)
            || (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
            || !string.Equals(uri.GetLeftPart(UriPartial.Authority), o, StringComparison.Ordinal));
        return malformed is null
            ? Result.Succeeded()
            : Failure.From(SessionLog<OriginCheckCsrfProtection>.SessionServiceInvalid(
                logger.ForOwner<OriginCheckCsrfProtection>(), configuration.Name, $"'{malformed}' in AllowedOrigins is not an origin (scheme://host[:port], nothing after it)"));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(51504, 61503)]
    [ReturnsResultCodeRange(101505, 101506)]
    public override Task<Result> Verify(
        HttpRequest request, SessionRecord session, ISessionAuthenticationConfiguration configuration, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var origin = request.Headers.Origin.ToString();
        if (origin.Length == 0)
            return Task.FromResult<Result>(Failure.From(SessionLog<OriginCheckCsrfProtection>.OriginMissing(
                logger.ForOwner<OriginCheckCsrfProtection>(), Name, request.Method, request.Path, configuration.Name)));

        if (configuration.AllowedOrigins is not { } allowed)
            return Task.FromResult<Result>(Failure.From(SessionLog<OriginCheckCsrfProtection>.SessionServiceInvalid(
                logger.ForOwner<OriginCheckCsrfProtection>(), configuration.Name, "OriginCheck lists no AllowedOrigins; name every origin the browser app is served from")));

        if (!Origins(allowed).Contains(origin, StringComparer.Ordinal))
            return Task.FromResult<Result>(Failure.From(SessionLog<OriginCheckCsrfProtection>.OriginNotListed(
                logger.ForOwner<OriginCheckCsrfProtection>(), Name, request.Method, request.Path, configuration.Name, origin)));

        SessionLog<OriginCheckCsrfProtection>.CsrfPassed(logger.ForOwner<OriginCheckCsrfProtection>(), Name, request.Method, request.Path, configuration.Name);
        return Task.FromResult<Result>(Result.Succeeded());
    }

    private static string[] Origins(string allowedOrigins)
        => allowedOrigins.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
