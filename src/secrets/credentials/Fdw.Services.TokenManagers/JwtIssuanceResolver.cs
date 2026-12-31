using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.TokenManagers.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.TokenManagers;

/// <summary>
/// Builds the issuer and its signing key from configuration, once, on first use.
/// </summary>
/// <remarks>
/// <para>
/// What this host signs as lives in <c>auth.TokenManager</c> and its <c>auth.JwtTokenManager</c>
/// body — rows in a database reached through a gateway that does not exist during the registration
/// phase. So registration declares the two seams and this resolves them the first time something
/// actually mints or validates, which is the first moment the rows can be read.
/// </para>
/// <para>
/// The minting and validating halves come from here together rather than being configured
/// separately. They have to agree on the key and the issuer, and two independent reads of the same
/// rows is how they drift.
/// </para>
/// </remarks>
internal sealed class JwtIssuanceResolver : IDisposable
{
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly IServiceProvider _services;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger<JwtIssuanceResolver> _logger;

    private JwtTokenIssuer? _issuer;
    private ISigningCredentialProvider? _credentials;

    /// <summary>Initializes a new instance of the <see cref="JwtIssuanceResolver"/> class.</summary>
    /// <param name="services">The container the providers come from.</param>
    /// <param name="authContextAccessor">Establishes context for platform issuer configuration reads.</param>
    /// <param name="logger">The logger.</param>
    public JwtIssuanceResolver(IServiceProvider services, IAuthenticationContextAccessor authContextAccessor, ILogger<JwtIssuanceResolver>? logger = null)
    {
        _services = services;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<JwtIssuanceResolver>.Instance;
    }

    /// <summary>Gets the issuer this host mints with.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ITokenIssuer>> Issuer(CancellationToken cancellationToken = default)
    {
        var ensured = await Ensure(cancellationToken).ConfigureAwait(false);

        return !ensured.HasSucceeded(out var issuance)
            ? ensured.PassUp<ITokenIssuer>()
            : Result<ITokenIssuer>.Succeeded(issuance.Issuer);
    }

    /// <summary>Gets the key this host signs and validates with.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ISigningCredentialProvider>> Credentials(
        CancellationToken cancellationToken = default)
    {
        var ensured = await Ensure(cancellationToken).ConfigureAwait(false);

        return !ensured.HasSucceeded(out var issuance)
            ? ensured.PassUp<ISigningCredentialProvider>()
            : Result<ISigningCredentialProvider>.Succeeded(issuance.Credentials);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _gate.Dispose();
        (_credentials as IDisposable)?.Dispose();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    // Why the pair is the answer (FDW-8862): the callers used to read the fields after a bare success, forced with `!`; the issuer and key are
    // now handed over by the call that made or found them, so no caller reads a field that may be null.
    private async Task<Result<(JwtTokenIssuer Issuer, ISigningCredentialProvider Credentials)>> Ensure(CancellationToken cancellationToken)
    {
        if (_issuer is { } heldIssuer && _credentials is { } heldCredentials)
            return Result<(JwtTokenIssuer Issuer, ISigningCredentialProvider Credentials)>.Succeeded((heldIssuer, heldCredentials));

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (_issuer is { } madeIssuer && _credentials is { } madeCredentials)
                return Result<(JwtTokenIssuer Issuer, ISigningCredentialProvider Credentials)>.Succeeded((madeIssuer, madeCredentials));

            IssuerLog<JwtIssuanceResolver>.ResolvingIssuance(_logger);

            using var systemScope = new SystemAuthenticationContextScope(_authContextAccessor);

            var headers = await _services
                .GetRequiredService<ITokenManagerConfigurationProvider>()
                .Get(cancellationToken)
                .ConfigureAwait(false);

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (headers.IsCancelled)
                return headers.PassUp<(JwtTokenIssuer Issuer, ISigningCredentialProvider Credentials)>();

            if (!headers.HasSucceeded(out var headersValue) || headersValue is not { } rows)
                return headers.Caused(IssuerLog<JwtIssuanceResolver>.HeadersUnreadable(_logger, headers.CurrentMessage)).PassUp<(JwtTokenIssuer Issuer, ISigningCredentialProvider Credentials)>();

            if (Select(rows) is not { } body)
                return Failure.From(IssuerLog<JwtIssuanceResolver>.NoJwtTokenManager(
                    _logger,
                    rows.Count == 0
                        ? "no rows"
                        : string.Join(", ", rows.Select(r => r.GetType().Name))));

            if (body.SecretManagerName is not { Length: > 0 } secretManager
                || body.SecretKeyName is not { Length: > 0 } secretKey)
                return Failure.From(IssuerLog<JwtIssuanceResolver>.SigningKeyNotLocatable(_logger, body.Name));

            if (body.Issuer is not { Length: > 0 } issuer)
                return Failure.From(IssuerLog<JwtIssuanceResolver>.IssuerMissing(_logger, body.Name));

            var lifetime = Lifetime(body.AccessTokenLifetime, body.Name);
            if (!lifetime.HasSucceeded(out var lifetimeValue))
                return lifetime.PassUp<(JwtTokenIssuer Issuer, ISigningCredentialProvider Credentials)>();

            var credentials = new SecretManagerSigningCredentialProvider(
                _services.GetRequiredService<ISecretManagerProvider>(),
                secretManager,
                secretKey,
                TokenManagerTypes.SigningCredentialCacheLifetime,
                _authContextAccessor,
                _services.GetService<ILogger<SecretManagerSigningCredentialProvider>>());

            var made = new JwtTokenIssuer(
                new JwtTokenIssuerConfiguration { Issuer = issuer, Lifetime = lifetimeValue },
                credentials,
                _services.GetService<ILogger<JwtTokenIssuer>>());

            _issuer = made;
            _credentials = credentials;

            IssuerLog<JwtIssuanceResolver>.IssuanceResolved(_logger, body.Name, issuer);
            return Result<(JwtTokenIssuer Issuer, ISigningCredentialProvider Credentials)>.Succeeded((made, credentials));
        }
        finally
        {
            _gate.Release();
        }
    }

    // Matched on the option type rather than a configured name: the name is a label someone chose,
    // and which option a row declares is what decides whether this code can serve it.
    private static JwtTokenManagerConfiguration? Select(IReadOnlyList<ITokenManagerImplementationConfiguration> rows) =>
        rows.OfType<JwtTokenManagerConfiguration>().FirstOrDefault();

    [ReturnsResultCodes(91192, 91194)]
    private Result<TimeSpan> Lifetime(string? configured, string name)
    {
        if (configured is not { Length: > 0 } value)
            return Failure.From(IssuerLog<JwtIssuanceResolver>.LifetimeMissing(_logger, name));

        try
        {
            return Result<TimeSpan>.Succeeded(XmlConvert.ToTimeSpan(value));
        }
        catch (FormatException ex)
        {
            return Failure.From(IssuerLog<JwtIssuanceResolver>.LifetimeUnreadable(_logger, ex, name, value));
        }
    }
}
