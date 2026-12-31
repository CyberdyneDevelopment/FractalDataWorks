using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Authentication.SignIns;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Validation;

/// <summary>
/// Validates the opaque credentials this host mints itself: agent keys and personal access tokens.
/// </summary>
/// <remarks>
/// <para>
/// The third mechanism beside <see cref="LocalKeyAuthenticationType"/> and
/// <see cref="JwtBearerAuthenticationType"/>, and the one the seed data has always named:
/// <c>auth.Authentication</c> carries an <c>ApiKey</c> row alongside <c>ApiJwtAuth</c> and
/// <c>AuthentikSso</c>, and until now nothing implemented it.
/// </para>
/// <para>
/// It belongs here rather than in the login flow because of what the credential IS. An
/// login-flow step runs once at login and ends by minting a token; even
/// the steps that accept an external credential exchange it for a fresh one. An agent key is the
/// opposite shape — long-lived, presented directly on every request, with nothing to issue and
/// nothing to exchange. Validating an inbound credential per request is what this collection is.
/// </para>
/// </remarks>
[Implementation(typeof(AuthenticationServiceTypes), "ApiKey")]
public sealed class ApiKeyAuthenticationType : AuthenticationServiceTypeBase
{
    private const string BearerPrefix = "Bearer ";

    /// <summary>The issuer an opaque credential is routed by.</summary>
    /// <remarks>
    /// A bearer token names its issuer and the selector reads it. An opaque credential names
    /// nothing — it is a lookup key — so it has no issuer to read, and the selector recognises it as
    /// a bearer value that is not a JWT and routes it under this well-known value instead.
    ///
    /// It is a real issuer rather than a sentinel: this host mints these credentials, so this host
    /// is who issued them. Routing them through the same binding lookup as every other scheme is
    /// deliberate — a branch that bypassed the bindings would be a second routing path to keep in
    /// step with the first.
    /// </remarks>
    public const string OpaqueCredentialIssuer = "fdw:opaque-credential";

    /// <summary>The prefix every ApiKey scheme name carries.</summary>
    public const string SchemePrefix = ApiKeyAuthenticationSchemes.Prefix;

    /// <summary>Initializes a new instance of the <see cref="ApiKeyAuthenticationType"/> class.</summary>
    public ApiKeyAuthenticationType()
        : base("ApiKey",
               "API Key",
               "Validates agent keys and personal access tokens this host minted", defaultContainerName: "ApiKeyAuthenticationServiceConfiguration")
    {
        // Every key's owner is read for its audience (FDW-8366), so a host that takes keys without what that read needs is refused at start
        // with a coded message. It is never a host that starts and then refuses every key. The users domain registers both services.
        Requires<IUserConfigurationProvider>(AuthenticationValidationLog<Services.Abstractions.ServiceRequirement>.UsersProviderNotRegistered);
        Requires<IAuthenticationContextAccessor>(AuthenticationValidationLog<Services.Abstractions.ServiceRequirement>.ContextAccessorNotRegistered);

        Registration((builder, loggerFactory) =>
        {
            // Transient for the same reason the other handlers are: the handler holds the scheme and
            // the request it was initialised for in fields, so one instance per resolution.
            builder.Services.TryAddTransient<ApiKeyAuthenticationHandler>();

            // The handler records a sign-in for every key request, so the host that takes this type holds the log it records in.
            var signIns = SignInLogRegistration.Register(builder.Services, (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<ApiKeyAuthenticationType>());
            if (!signIns.IsSuccess)
                return signIns.PassUp<IHostApplicationBuilder>();
            builder.Services.AddHttpContextAccessor();
            builder.Services.TryAddSingleton<ISignInCaller, HttpSignInCaller>();

            builder.Services.AddSingleton<IApiKeyAuthenticationConfigurationProvider, ApiKeyAuthenticationConfigurationProvider>(sp => new ApiKeyAuthenticationConfigurationProvider(sp.GetRequiredService<ILogger<ApiKeyAuthenticationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthenticationServiceTypes.ConfigurationConnection, PathName, Container));
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

        // Initialize, because both providers have to be resolvable: the option is the only thing that
        // knows which implementation it is, and the domain provider dispatches by the name registered
        // here. Without this the domain row names a kind the registry has never heard of, and the
        // read fails at the point a credential arrives rather than at startup -- the gap this option
        // shipped with: every sibling kind (LocalKey, JwtBearer) registers itself here, and this one
        // never did, so a row naming "ApiKey" could never be read.
        Initialization((host, loggerFactory) =>
        {
            var attached = host.Services.GetRequiredService<IAuthenticationServiceConfigurationProvider>()
                .Register(Name, host.Services.GetRequiredService<IApiKeyAuthenticationConfigurationProvider>());
            if (!attached.IsSuccess)
                return attached.PassUp<IHost>();

            return Result<IHost>.Succeeded(host);
        });
    }

    /// <summary>Whether an Authorization header carries an opaque credential: a bearer value that is not a JWT.</summary>
    /// <remarks>
    /// Not recognised by prefix. What an agent key or personal access token begins with is the
    /// credential service's configuration (<c>CredentialPrefix</c>, FDW-939), which the router cannot
    /// read per request; what it can see is that the value is not a three-segment JWT, so there is
    /// no issuer in it to route by.
    /// </remarks>
    /// <param name="authorization">The raw Authorization header value.</param>
    /// <returns>True for a non-empty bearer value that is not three dot-separated segments.</returns>
    public static bool IsOpaqueCredential(string authorization)
        => authorization is not null
           && authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
           && authorization[BearerPrefix.Length..].Trim() is { Length: > 0 } value
           && value.Split('.').Length != 3;

    /// <summary>The scheme name this option registers for a given entry.</summary>
    /// <param name="serviceName">The declared entry's name.</param>
    /// <returns>The scheme name.</returns>
    public static string SchemeNameFor(string serviceName) => SchemePrefix + serviceName;

    /// <inheritdoc />
    public override string[] SupportedProtocols => ["ApiKey"];

    /// <inheritdoc />
    public override string ProviderName => "Fdw.Services.Authentication";

    /// <inheritdoc />
    public override IReadOnlyList<string> SupportedFlows => ["ClientCredentials"];

    /// <inheritdoc />
    public override IReadOnlyList<string> SupportedTokenTypes => ["AgentKey", "PersonalAccessToken"];

    /// <inheritdoc />
    /// <remarks>
    /// Ahead of the token options: an opaque credential is recognised by its prefix without parsing
    /// anything, so trying it first costs nothing when it does not match.
    /// </remarks>
    public override int Priority => 5;

    /// <inheritdoc />
    /// <remarks>
    /// False: the credential carries no tenant. It is bound to a user at creation time and nothing
    /// in it names a tenant to operate under, so the permissions it resolves are the untenanted set.
    /// </remarks>
    public override bool SupportsMultiTenant => false;

    /// <inheritdoc />
    public override bool SupportsTokenCaching => false;

    /// <inheritdoc />
    [ReturnsResultCodes(61101)]
    public override Result<AuthenticationSchemeBinding> TakeScheme(
        IAuthenticationServiceImplementationConfiguration configuration,
        IAuthenticationSchemeProvider schemes,
        IServiceProvider services,
        ILoggerFactory? loggerFactory)
    {
        var log = loggerFactory?.CreateLogger<ApiKeyAuthenticationType>()
            ?? NullLogger<ApiKeyAuthenticationType>.Instance;

        if (configuration.Name is not { Length: > 0 } serviceName)
        {
            return Failure.From(AuthenticationValidationLog<ApiKeyAuthenticationType>.EntryMissingName(log, "(unnamed)"));
        }

        // No Authority is read from the row. The other options need one because a token names its
        // issuer and the scheme must match it; these credentials name nothing, so a row carrying an
        // authority for this kind would be describing something that is never consulted.
        schemes.AddScheme(new AuthenticationScheme(
            SchemeNameFor(serviceName), displayName: null, handlerType: typeof(ApiKeyAuthenticationHandler)));

        return Result<AuthenticationSchemeBinding>.Succeeded(new AuthenticationSchemeBinding(serviceName, OpaqueCredentialIssuer, SchemeNameFor(serviceName)));
    }
}
