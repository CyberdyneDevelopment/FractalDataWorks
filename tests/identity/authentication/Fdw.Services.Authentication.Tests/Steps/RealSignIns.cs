using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Sessions;
using Fdw.Services.Authentication.Validation;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Fdw.Services.TokenManagers;
using Fdw.Services.TokenManagers.Abstractions;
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
/// The sign-ins of one scenario and the checks that answer every request. The revocation store with its query, the token issuer and the two
/// checks (the LocalKey scheme and the session authenticator) are the real ones. The database under the store is a stand-in that keeps the
/// rows written and applies the store's own filter to them. The saved sessions are stand-ins too.
/// </summary>
internal sealed class RealSignIns : IDisposable
{
    private const string ServiceName = "ReferenceApi";
    private const string SessionServiceName = "ConsoleSession";
    private const string Issuer = "https://fdw.test";
    private const string TokenAudience = "reference-api";

    private readonly List<UserTokenRevocationEntry> _cutOffs = [];
    private readonly Dictionary<string, (string Token, SessionRecord Session)> _signIns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid> _people = new(StringComparer.Ordinal);
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly Mock<ISigningCredentialProvider> _key = new();
    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;

    public RealSignIns()
    {
        var credentials = new SigningCredentials(new RsaSecurityKey(_rsa) { KeyId = "test-key" }, SecurityAlgorithms.RsaSha256);
        _key.Setup(k => k.Current(It.IsAny<CancellationToken>())).ReturnsAsync(Result<SigningCredentials>.Succeeded(credentials));

        // The store's connection, as a host's configuration schema declares it. The real store comes from the domain's own registration.
        AuthConnection.Declare("AuthDb").ShouldBeTrue();
        var builder = Host.CreateApplicationBuilder();
        TokenManagerTypes.Register(builder).IsSuccess.ShouldBeTrue();
        builder.Services.AddSingleton(Database());
        _services = builder.Services.BuildServiceProvider();
        _scope = _services.CreateScope();
    }

    /// <summary>Gets or sets a value indicating whether the database refuses to take a cut-off, so sign-ins cannot be ended.</summary>
    public bool Unendable { get; set; }

    /// <summary>Gets the real revocation store.</summary>
    public ITokenRevocationStore Revocations => _scope.ServiceProvider.GetRequiredService<ITokenRevocationStore>();

    /// <summary>Signs a person in: an access token and a session, kept as the ones the person has.</summary>
    /// <param name="name">The name the scenario knows the person by.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the person is signed in.</returns>
    public async Task SignIn(string name, Guid userId, CancellationToken cancellationToken)
    {
        _people[name] = userId;
        _signIns[name] = await NewSignIn(userId, cancellationToken);
    }

    /// <summary>Whether the access token and the session the person has are accepted.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether each is accepted.</returns>
    public Task<(bool Token, bool Session)> Accepted(string name, CancellationToken cancellationToken)
        => Accepted(_signIns[name], cancellationToken);

    /// <summary>Whether a token and a session the person gets now are accepted.</summary>
    /// <param name="name">The name the scenario knows the person by.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether each is accepted.</returns>
    public async Task<(bool Token, bool Session)> AcceptedAfterSigningInAgain(string name, Guid userId, CancellationToken cancellationToken)
    {
        // A token says when it was issued to the millisecond, so one issued in the cut-off's own millisecond is refused (FDW-5655).
        while (_cutOffs.Exists(row => row.RevokedAt.ToUnixTimeMilliseconds() >= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
            await Task.Delay(1, cancellationToken);

        return await Accepted(await NewSignIn(userId, cancellationToken), cancellationToken);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
        _rsa.Dispose();
    }

    private async Task<(string Token, SessionRecord Session)> NewSignIn(Guid userId, CancellationToken cancellationToken)
    {
        var request = new IssuanceRequest
        {
            PrincipalId = userId,
            TenantId = Guid.CreateVersion7(),
            Audience = TokenAudience,
            Scopes = [],
            AuthenticationMethods = ["pwd"],
        };
        var issued = await new JwtTokenIssuer(new JwtTokenIssuerConfiguration { Issuer = Issuer, Lifetime = TimeSpan.FromMinutes(15) }, _key.Object)
            .Issue(request, cancellationToken);
        issued.HasSucceeded(out var issuedValue).ShouldBeTrue(issued.CurrentMessage);

        var createdAt = DateTimeOffset.UtcNow;
        return (issuedValue!.AccessToken, new SessionRecord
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
            .ReturnsAsync(Result<SessionRecord>.Succeeded(signIn.Session));
        var session = await new SessionAuthenticator(sessions.Object, Revocations)
            .Authenticate("raw-session-id", SessionServiceName, "Session", cancellationToken);

        return ((await AuthenticateToken(signIn.Token)).Succeeded, session.HasSucceeded(out _));
    }

    private async Task<AuthenticateResult> AuthenticateToken(string token)
    {
        var configuration = new Mock<IAuthenticationServiceConfigurationProvider>();
        configuration.Setup(p => p.Get(ServiceName, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IAuthenticationServiceImplementationConfiguration>.Succeeded(new LocalKeyAuthenticationConfiguration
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
                if (!Unendable)
                    _cutOffs.AddRange((IEnumerable<UserTokenRevocationEntry>)((IDataCommandWithInput)command).InputData!);

                return Unendable
                    ? Failure.From(new GenericMessage(MessageSeverity.Error, "the database did not take the row", "STORE-90001"))
                    : Result<int>.Succeeded(1);
            });
        gateway.Setup(g => g.Execute<IEnumerable<UserTokenRevocationEntry>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                Result<IEnumerable<UserTokenRevocationEntry>>.Succeeded([.. _cutOffs.Where(row => Satisfies(row, command))]));

        // No single token is revoked here.
        gateway.Setup(g => g.Execute<IEnumerable<RevokedAccessTokenEntry>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<RevokedAccessTokenEntry>>.Succeeded([]));

        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get("AuthDb")).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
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
            NullLogger.Instance).ShouldHaveSucceeded();
}
