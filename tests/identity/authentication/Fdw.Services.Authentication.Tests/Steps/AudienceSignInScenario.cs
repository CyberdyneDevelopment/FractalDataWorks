using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Sessions;
using Fdw.Services.Authentication.Validation;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.TokenManagers;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Shouldly;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// What one scenario of AudienceSignIns.feature holds (FDW-8366). The audience endpoints, the revocation store with its query, the token
/// issuer and the two checks every request goes through (the LocalKey scheme and the session authenticator) are the real ones. The database
/// under the store is a stand-in that keeps the rows written and applies the store's own filter to them. The users, the tenants, the audit
/// and the saved sessions are stand-ins too.
/// </summary>
internal sealed class AudienceSignInScenario : IDisposable
{
    private const string ServiceName = "ReferenceApi";
    private const string SessionServiceName = "ConsoleSession";
    private const string Issuer = "https://fdw.test";
    private const string TokenAudience = "reference-api";

    private readonly List<UserTokenRevocationEntry> _cutOffs = [];
    private readonly Dictionary<string, UserImplementationConfiguration> _users = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid> _tenants = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Token, SessionRecord Session)> _signIns = new(StringComparer.Ordinal);
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly Mock<ISigningCredentialProvider> _key = new();
    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;

    public AudienceSignInScenario()
    {
        var credentials = new SigningCredentials(new RsaSecurityKey(_rsa) { KeyId = "test-key" }, SecurityAlgorithms.RsaSha256);
        _key.Setup(k => k.Current(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<SigningCredentials>.Success(credentials));

        // The store's connection, as a host's configuration schema declares it. The real store comes from the domain's own registration.
        AuthConnection.Declare("AuthDb").ShouldBeTrue();
        var builder = Host.CreateApplicationBuilder();
        TokenManagerTypes.Register(builder).IsSuccess.ShouldBeTrue();
        builder.Services.AddSingleton(Database());
        _services = builder.Services.BuildServiceProvider();
        _scope = _services.CreateScope();
    }

    /// <summary>Gets the status of the answer to the last change.</summary>
    public int Status { get; private set; }

    private ITokenRevocationStore Revocations => _scope.ServiceProvider.GetRequiredService<ITokenRevocationStore>();

    /// <summary>Adds a user with an audience.</summary>
    /// <param name="username">The user.</param>
    /// <param name="audience">The tenant it serves.</param>
    public void Add(string username, string audience)
        => _users[username] = new UserImplementationConfiguration { Id = Guid.CreateVersion7(), Username = username, AudienceTenantId = Tenant(audience) };

    /// <summary>Signs a user in: an access token and a session, kept as the ones the user has.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the user is signed in.</returns>
    public async Task SignIn(string username, CancellationToken cancellationToken) => _signIns[username] = await NewSignIn(username, cancellationToken);

    /// <summary>Whether the access token and the session the user has are accepted.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether each is accepted.</returns>
    public Task<(bool Token, bool Session)> Accepted(string username, CancellationToken cancellationToken)
        => Accepted(_signIns[username], cancellationToken);

    /// <summary>Whether a token and a session the user gets now are accepted.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether each is accepted.</returns>
    public async Task<(bool Token, bool Session)> AcceptedAfterSigningInAgain(string username, CancellationToken cancellationToken)
    {
        // A token says when it was issued to the millisecond, so one issued in the cut-off's own millisecond is refused (FDW-5655).
        while (_cutOffs.Exists(row => row.RevokedAt.ToUnixTimeMilliseconds() >= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
            await Task.Delay(1, cancellationToken);

        return await Accepted(await NewSignIn(username, cancellationToken), cancellationToken);
    }

    /// <summary>Changes a user's audience through the endpoint: to a tenant, or to none.</summary>
    /// <param name="username">The user.</param>
    /// <param name="audience">The tenant, or null to remove the audience.</param>
    /// <param name="platformAdministrator">Whether the caller is a platform administrator.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Change(string username, string? audience, bool platformAdministrator, CancellationToken cancellationToken)
    {
        if (audience is not null)
        {
            var set = Factory.Create<SetAudience>(Context(platformAdministrator), Users(), Tenants());
            await set.HandleAsync(new SetUserAudienceRequest { IdOrName = username, TenantId = Tenant(audience) }, cancellationToken);
            Status = set.HttpContext.Response.StatusCode;
            return;
        }

        var clear = Factory.Create<ClearAudience>(Context(platformAdministrator), Users());
        await clear.HandleAsync(new UserScopedRequest { IdOrName = username }, cancellationToken);
        Status = clear.HttpContext.Response.StatusCode;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
        _rsa.Dispose();
    }

    private Guid Tenant(string name) => _tenants.TryGetValue(name, out var known) ? known : _tenants[name] = Guid.CreateVersion7();

    private async Task<(string Token, SessionRecord Session)> NewSignIn(string username, CancellationToken cancellationToken)
    {
        var request = new IssuanceRequest
        {
            PrincipalId = _users[username].Id,
            TenantId = Guid.CreateVersion7(),
            Audience = TokenAudience,
            Scopes = [],
            AuthenticationMethods = ["pwd"],
        };
        var issued = await new JwtTokenIssuer(new JwtTokenIssuerConfiguration { Issuer = Issuer, Lifetime = TimeSpan.FromMinutes(15) }, _key.Object)
            .Issue(request, cancellationToken);
        issued.IsSuccess.ShouldBeTrue(issued.CurrentMessage);

        var createdAt = DateTimeOffset.UtcNow;
        return (issued.Value!.AccessToken, new SessionRecord
        {
            Id = Guid.CreateVersion7(createdAt),
            ServiceName = SessionServiceName,
            UserId = request.PrincipalId,
            CreatedAt = createdAt,
            AbsoluteExpiresAt = createdAt.AddHours(1),
            Assertion = request,
        });
    }

    private async Task<(bool Token, bool Session)> Accepted((string Token, SessionRecord Session) signIn, CancellationToken cancellationToken)
    {
        var sessions = new Mock<ISessionStore>();
        sessions.Setup(s => s.Use("raw-session-id", SessionServiceName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<SessionRecord>.Success(signIn.Session));
        var session = await new SessionAuthenticator(sessions.Object, Revocations)
            .Authenticate("raw-session-id", SessionServiceName, "Session", cancellationToken);

        return ((await AuthenticateToken(signIn.Token)).Succeeded, session.IsSuccess);
    }

    private async Task<AuthenticateResult> AuthenticateToken(string token)
    {
        var configuration = new Mock<IAuthenticationServiceConfigurationProvider>();
        configuration.Setup(p => p.Get(ServiceName, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IAuthenticationServiceImplementationConfiguration>.Success(new LocalKeyAuthenticationConfiguration
            {
                Name = ServiceName,
                Authority = Issuer,
                Audience = TokenAudience,
            }));
        var handler = new LocalKeyAuthenticationHandler(configuration.Object, _key.Object, Revocations);
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer " + token;
        await handler.InitializeAsync(
            new AuthenticationScheme(LocalKeyAuthenticationType.SchemeNameFor(ServiceName), null, typeof(LocalKeyAuthenticationHandler)), context);
        return await handler.AuthenticateAsync();
    }

    private IConfigurationGatewayProvider Database()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
            {
                _cutOffs.AddRange((IEnumerable<UserTokenRevocationEntry>)((IDataCommandWithInput)command).InputData!);
                return GenericResult<int>.Success(1);
            });
        gateway.Setup(g => g.Execute<IEnumerable<UserTokenRevocationEntry>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                GenericResult<IEnumerable<UserTokenRevocationEntry>>.Success([.. _cutOffs.Where(row => Satisfies(row, command))]));

        // No single token is revoked here.
        gateway.Setup(g => g.Execute<IEnumerable<RevokedAccessTokenEntry>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<RevokedAccessTokenEntry>>.Success([]));

        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get("AuthDb")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        return gateways.Object;
    }

    // The store's own filter. A query without one fails here instead of matching every row.
    private static bool Satisfies(UserTokenRevocationEntry row, IDataCommand command)
        => InMemoryQuery.Matches(
            new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                [nameof(UserTokenRevocationEntry.UserId)] = row.UserId,
                [nameof(UserTokenRevocationEntry.RevokedAt)] = row.RevokedAt,
            },
            ((IQueryCommand)command).Filter!.Root!,
            NullLogger.Instance).Value;

    private IUserConfigurationProvider Users()
    {
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string username, CancellationToken _) => GenericResult<IUserImplementationConfiguration>.Success(_users[username]));
        users.Setup(u => u.Change(
                It.IsAny<Guid>(), It.IsAny<Func<IUserImplementationConfiguration, IGenericResult>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, Func<IUserImplementationConfiguration, IGenericResult> change, CancellationToken _) =>
            {
                var user = _users.Values.Single(held => held.Id == id);
                var changed = change(user);
                return changed.IsFailure
                    ? changed.ToNewResult<IUserImplementationConfiguration>()
                    : GenericResult<IUserImplementationConfiguration>.Success(user);
            });
        return users.Object;
    }

    private static ITenantProvider Tenants()
    {
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => GenericResult<ITenant>.Success(Mock.Of<ITenant>(t => t.Id == id)));
        return tenants.Object;
    }

    private Action<DefaultHttpContext> Context(bool platformAdministrator)
        => context =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, Guid.CreateVersion7().ToString())], "test"));
            var roles = new Mock<ISystemRoleConfiguration>();
            roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(platformAdministrator);
            var audit = new Mock<IAdministrativeAudit>();
            audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
            context.AddTestServices(services =>
            {
                services.AddSingleton(roles.Object);
                services.AddSingleton(audit.Object);
                services.AddSingleton(Revocations);
                services.AddSingleton(new UserAudiencePolicy(false));
            });
        };

    private sealed class SetAudience(IUserConfigurationProvider users, ITenantProvider tenants)
        : SetUserAudienceEndpointBase(users, tenants, NullLogger.Instance);

    private sealed class ClearAudience(IUserConfigurationProvider users)
        : ClearUserAudienceEndpointBase(users, NullLogger.Instance);
}
