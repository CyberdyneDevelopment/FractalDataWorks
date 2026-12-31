using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.TokenManagers.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Fdw.Conventions;

namespace Fdw.Services.TokenManagers;

/// <summary>
/// Mints a signed JWT asserting what a completed flow established.
/// </summary>
/// <remarks>
/// Follows the access-token profile in RFC 9068, so a resource server can verify one without
/// agreeing a private convention first. It mints and nothing else — what may be minted was settled
/// before this is reached.
/// </remarks>
public sealed class JwtTokenIssuer : ITokenIssuer
{
    private readonly JwtTokenIssuerConfiguration _configuration;
    private readonly ISigningCredentialProvider _credentials;
    private readonly ILogger<JwtTokenIssuer> _logger;

    /// <summary>Initializes a new instance of the <see cref="JwtTokenIssuer"/> class.</summary>
    /// <param name="configuration">Issuer identity and token lifetime.</param>
    /// <param name="credentials">Supplies the current signing key.</param>
    /// <param name="logger">The logger.</param>
    public JwtTokenIssuer(
        JwtTokenIssuerConfiguration configuration,
        ISigningCredentialProvider credentials,
        ILogger<JwtTokenIssuer>? logger = null)
    {
        _configuration = configuration;
        _credentials = credentials;
        _logger = logger ?? NullLogger<JwtTokenIssuer>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IssuedToken>> Issue(
        IssuanceRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Failure.From(IssuerLog<JwtTokenIssuer>.RequestMissing(_logger));

        if (string.IsNullOrWhiteSpace(request.Audience))
            return Failure.From(IssuerLog<JwtTokenIssuer>.AudienceMissing(_logger));

        // Validated, never rewritten (see Fdw.Services.Authentication.Validation.IssuerName.Read):
        // the validation side compares against auth.JwtTokenManager.Issuer exactly as configured, so
        // minting anything other than that exact string -- including a Uri-canonicalised form --
        // guarantees a mismatch.
        if (!Uri.TryCreate(_configuration.Issuer, UriKind.Absolute, out var issuerUri)
            || (!string.Equals(issuerUri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && !string.Equals(issuerUri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)))
        {
            return Failure.From(IssuerLog<JwtTokenIssuer>.IssuerNotAbsolute(_logger, _configuration.Issuer));
        }

        var signing = await _credentials.Current(cancellationToken).ConfigureAwait(false);
        if (!signing.HasSucceeded(out var signingValue))
            return signing.PassUp<IssuedToken>();

        var issuedAt = DateTimeOffset.UtcNow;
        var expiry = Expiry(request, issuedAt);
        if (!expiry.HasSucceeded(out var expiryValue))
            return expiry.PassUp<IssuedToken>();

        var expiresAt = expiryValue;

        // Minted from the issue instant itself, never from a second clock reading: the jti is the token's
        // issue sequence (TokenIssueSequence), the instant a user-wide revocation cut-off is compared with.
        // iat has whole seconds only, and a jti read a moment later than issuedAt would place the token
        // after a cut-off that landed in between (FDW-5655).
        var jti = Guid.CreateVersion7(issuedAt);

        var assembled = Claims(request, jti);
        if (!assembled.HasSucceeded(out var assembledValue))
            return assembled.PassUp<IssuedToken>();

        var claims = assembledValue!;

        IssuerLog<JwtTokenIssuer>.Minting(_logger, request.Audience, claims.Count);
        IssuerLog<JwtTokenIssuer>.ClaimTypesAssembled(_logger, request.Audience, string.Join(", ", claims.Keys));

        var token = new JsonWebTokenHandler
        {
            SetDefaultTimesOnTokenCreation = false,
        }
        .CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _configuration.Issuer,
            Audience = request.Audience,
            Claims = claims,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = signingValue,
            TokenType = "at+jwt",
        });

        IssuerLog<JwtTokenIssuer>.Issued(_logger, request.Audience, request.PrincipalId, request.Acr ?? LogPlaceholders.NoLevel);

        return Result<IssuedToken>.Succeeded(new IssuedToken
        {
            AccessToken = token,
            TokenType = "Bearer",
            ExpiresAt = expiresAt,
        });
    }

    // When the token expires: the configured lifetime, capped by the claims it carries (FDW-862). Refused when that cap has already passed.
    [ReturnsResultCodes(51210)]
    private Result<DateTimeOffset> Expiry(IssuanceRequest request, DateTimeOffset issuedAt)
    {
        var expiresAt = issuedAt.Add(_configuration.Lifetime);

        // The configured lifetime is a ceiling, not a promise: a token never outlives the claims it
        // carries (FDW-862). A cap already passed means what the token would assert is no longer true,
        // and minting one that is born expired would only look like success.
        if (request.ValidUntil is { } validUntil && validUntil < expiresAt)
        {
            if (validUntil <= issuedAt)
                return Failure.From(IssuerLog<JwtTokenIssuer>.ClaimsAlreadyExpired(_logger, request.Audience, request.PrincipalId, validUntil));

            IssuerLog<JwtTokenIssuer>.ExpiryCapped(_logger, request.Audience, request.PrincipalId, expiresAt, validUntil);
            expiresAt = validUntil;
        }

        return Result<DateTimeOffset>.Succeeded(expiresAt);
    }

    // The token's claims: the identity, tenant, scope and jti, the assurance (amr, acr), the RFC 9396 authorization_details (FDW-9648), then the
    // request's own claims, which never replace one already set.
    [ReturnsResultCodes(91010, 91211)]
    private Result<Dictionary<string, object>> Claims(IssuanceRequest request, Guid jti)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [ClaimDefinitions.sub.Name] = request.PrincipalId.ToString(),

            // Same value under the .NET-standard claim type, alongside "sub" rather than instead of
            // it: every consumer that resolves the caller via System.Security.Claims.ClaimTypes.
            // NameIdentifier (the ASP.NET Core convention several endpoint bases already assume)
            // finds it without a bespoke "sub" fallback at each of those call sites -- one place
            // decides what a claim is called, same as tenantId below.
            [ClaimTypes.NameIdentifier] = request.PrincipalId.ToString(),

            // A per-token identifier, distinct from the principal it was issued for: revocation
            // (LogoutEndpoint -> ITokenRevocationStore) targets one presented token, never every
            // token a principal happens to hold.
            [ClaimDefinitions.jti.Name] = jti.ToString(),

            // ClaimDefinitions rather than a literal: the RLS path reads the tenant through the
            // same definition, and a token minting "tid" while the session-context builder looks
            // for "tenantId" produces a request that reaches the database with no tenant scoping
            // at all. One place decides what a claim is called.
            [ClaimDefinitions.tenantId.Name] = request.TenantId.ToString(),

            // RFC 9068 §2.2 — a JWT access token is typed, so a resource server can refuse an
            // id_token presented in its place rather than accepting one that happens to verify.
            ["scope"] = string.Join(' ', request.Scopes),
        };

        if (request.AuthenticationMethods.Count > 0)
            claims["amr"] = request.AuthenticationMethods;

        if (!string.IsNullOrWhiteSpace(request.Acr))
            claims["acr"] = request.Acr;

        // RFC 9396 section 9.1: one JSON array of the details' objects, set before the claims below so a claim of the same name cannot
        // replace it with strings (FDW-9648).
        if (request.AuthorizationDetails.Count > 0)
        {
            var details = Details(request);
            if (!details.HasSucceeded(out var detailsValue))
                return details.PassUp<Dictionary<string, object>>();

            claims[ClaimDefinitions.authorization_details.Name] = detailsValue;
        }

        // Why the list is unwrapped when it holds one value: a resource server reading "sub" expects
        // a string, and a single-element array is not one. Only genuinely repeated claims - perm,
        // roles - stay arrays, which is what a reader of those expects.
        foreach (var (type, values) in request.Claims)
        {
            if (values.Count == 0)
                continue;

            claims.TryAdd(type, values.Count == 1 ? values[0] : values);
        }

        return Result<Dictionary<string, object>>.Succeeded(claims);
    }

    // The details as the one JSON array the token carries. A value that is not exactly one JSON object is refused: a value holding two would
    // carry a detail the runner never checked, and a string would carry none a resource server can read.
    [ReturnsResultCodes(91211)]
    private Result<JsonElement> Details(IssuanceRequest request)
    {
        try
        {
            using var document = JsonDocument.Parse($"[{string.Join(',', request.AuthorizationDetails)}]");
            var elements = document.RootElement.EnumerateArray().ToList();
            return elements.Count == request.AuthorizationDetails.Count && elements.All(element => element.ValueKind == JsonValueKind.Object)
                ? Result<JsonElement>.Succeeded(document.RootElement.Clone())
                : Failure.From(IssuerLog<JwtTokenIssuer>.AuthorizationDetailsUnreadable(
                    _logger, request.Audience, "a value is not exactly one JSON object"));
        }
        catch (JsonException ex)
        {
            return Failure.From(IssuerLog<JwtTokenIssuer>.AuthorizationDetailsUnreadable(_logger, request.Audience, ex.Message));
        }
    }
}
