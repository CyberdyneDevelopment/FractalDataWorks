using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Execution;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Authentication.Recheck;
using Fdw.Services.Authentication.Sessions;
using Fdw.Services.Authentication.Tests.Flow;
using Fdw.Services.Authentication.Validation;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.TokenManagers;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Shouldly;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// What one scenario of SignInOvertaken.feature holds (FDW-8503). The runner, the check after issue, the revocation store with its query,
/// the token issuer, the two checks every request goes through, the delegation token provider and the act-as-role service are the real
/// ones. The database under the revocation store is a stand-in that keeps the rows written and applies the store's own filter to them. The
/// users' access, the saved sessions, the suspended flows' storage and the settings are stand-ins; a suspended flow is kept in the shape the
/// real store serializes.
/// </summary>
internal sealed class OvertakenSignInScenario : IDisposable
{
    private const string FlowName = "test-flow";
    private const string ServiceName = "ReferenceApi";
    private const string SessionServiceName = "ConsoleSession";
    private const string Issuer = "https://fdw.test";
    private const string TokenAudience = "reference-api";
    private const string ReadFailureCode = "MSSQL-70000";

    private readonly List<UserTokenRevocationEntry> _cutOffs = [];
    private readonly Dictionary<string, Guid> _users = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> _access = [];
    private readonly Dictionary<string, SessionRecord> _sessions = new(StringComparer.Ordinal);
    private readonly SerializingExecutions _executions = new();
    private readonly RecordingSignIns _signIns = new();
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly Mock<ISigningCredentialProvider> _key = new();
    private readonly TaskCompletionSource _writeCutOff = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;

    private string? _changedWhileRead;
    private bool _writtenSlowly;
    private bool _holdNextCutOff;
    private Task? _slowChange;
    private string? _checkSetting;
    private IssuedToken? _token;
    private IssuedToken? _session;
    private string? _resumeToken;
    private Guid _signingIn;

    public OvertakenSignInScenario()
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

    /// <summary>Gets or sets a value indicating whether the flow waits after the access is read.</summary>
    public bool WaitsAfterTheRead { get; set; }

    /// <summary>Gets or sets a value indicating whether the flow sends the user to an external provider first.</summary>
    public bool ExternalProviderFirst { get; set; }

    /// <summary>Gets or sets a value indicating whether the ended sign-ins cannot be read.</summary>
    public bool EndingsUnreadable { get; set; }

    /// <summary>Gets the result of the last run or resume.</summary>
    public IGenericResult<FlowResult>? Outcome { get; private set; }

    /// <summary>Gets the number of sign-ins recorded.</summary>
    public int SignInsRecorded => _signIns.Recorded.Count;

    /// <summary>Gets the token forwarded by the last outbound call; null when none was.</summary>
    public string? Forwarded { get; private set; }

    /// <summary>Gets the result of the last request to act with a role.</summary>
    public IGenericResult? Acted { get; private set; }

    /// <summary>Gets the number of times a session cookie was set.</summary>
    public int CookiesSet { get; private set; }

    private ITokenRevocationStore Revocations => _scope.ServiceProvider.GetRequiredService<ITokenRevocationStore>();

    private HttpContext? Request { get; set; }

    /// <summary>Adds a user with an access.</summary>
    /// <param name="username">The user.</param>
    /// <param name="access">The permission the user holds.</param>
    public void Add(string username, string access)
    {
        _users[username] = Guid.CreateVersion7();
        _access[_users[username]] = access;
    }

    /// <summary>Switches the check after issue off, as a stored server setting.</summary>
    public void SwitchTheCheckOff() => _checkSetting = "false";

    /// <summary>States that a user's access is changed while a sign-in reads it.</summary>
    /// <param name="username">The user whose access changes.</param>
    /// <param name="slowly">Whether the cut-off is still being written when the sign-in ends.</param>
    public void ChangeWhileRead(string username, bool slowly)
    {
        _changedWhileRead = username;
        _writtenSlowly = slowly;
    }

    /// <summary>Changes a user's access: stored first, then the user's sign-ins ended.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the sign-ins are ended.</returns>
    public async Task Change(string username, CancellationToken cancellationToken)
    {
        _access[_users[username]] = "new";
        (await Revocations.RevokeAll(_users[username], DateTimeOffset.UtcNow, cancellationToken)).IsSuccess.ShouldBeTrue();
        await PastTheCutOffs(cancellationToken);
    }

    /// <summary>Lets the cut-off that was being written be written, and waits for the change to end.</summary>
    /// <returns>A task that ends when the change has ended.</returns>
    public async Task FinishWritingTheCutOff()
    {
        _writeCutOff.SetResult();
        await _slowChange.ShouldNotBeNull();
    }

    /// <summary>Runs the sign-in flow for a user.</summary>
    /// <param name="username">The user.</param>
    /// <param name="session">Whether the flow gives a session; otherwise a token.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the flow has ended or suspended.</returns>
    public async Task SignIn(string username, bool session, CancellationToken cancellationToken)
    {
        _signingIn = _users[username];
        var flow = Flow(session);
        Keep(await Runner(flow).Run(flow, cancellationToken), session);
    }

    /// <summary>Resumes the suspended sign-in.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the flow has ended.</returns>
    public async Task Resume(CancellationToken cancellationToken)
        => Keep(await Runner(Flow(false)).Resume(_resumeToken.ShouldNotBeNull(), cancellationToken), false);

    /// <summary>Stores a suspended sign-in without the moment its access was read, as one stored before 1.8.0 is.</summary>
    /// <param name="username">The user signing in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when it is stored.</returns>
    public async Task StoreWithoutTheReadMoment(string username, CancellationToken cancellationToken)
    {
        _signingIn = _users[username];
        var context = new AuthenticationContextData
        {
            Subject = SubjectOf(_signingIn),
            Principal = new Principal { Id = _signingIn, TenantId = _tenantId },
            Decision = new Decision { Permitted = true, Reason = "test" },
        }.ToContext();
        var stored = await _executions.Suspend(
            new ExecutionRecord
            {
                Id = Guid.CreateVersion7(),
                FlowName = FlowName,
                Context = context.Value!,
                CurrentStepIndex = Flow(false).Steps.Count,
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5),
            },
            cancellationToken);
        _resumeToken = stored.Value;
    }

    /// <summary>The access the issued token carries.</summary>
    /// <returns>The permissions in the token.</returns>
    public string[] TokenAccess()
        => [.. new JsonWebToken(_token.ShouldNotBeNull().AccessToken).Claims
            .Where(claim => string.Equals(claim.Type, ClaimDefinitions.perm.Name, StringComparison.Ordinal))
            .Select(claim => claim.Value)];

    /// <summary>Whether the token issued is accepted.</summary>
    /// <returns>Whether the LocalKey scheme accepts it.</returns>
    public async Task<bool> TokenIsAccepted() => (await AuthenticateToken(_token.ShouldNotBeNull().AccessToken)).Succeeded;

    /// <summary>Whether the session issued is accepted.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the session authenticator accepts it.</returns>
    public async Task<bool> SessionIsAccepted(CancellationToken cancellationToken)
        => (await Authenticate(_session.ShouldNotBeNull().AccessToken, cancellationToken)).IsSuccess;

    /// <summary>Accepts a request that carries the session.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is accepted.</returns>
    public async Task AcceptARequest(CancellationToken cancellationToken)
    {
        var accepted = await Authenticate(_session.ShouldNotBeNull().AccessToken, cancellationToken);
        accepted.IsSuccess.ShouldBeTrue(accepted.CurrentMessage);
        Request = new DefaultHttpContext { User = accepted.Value!.Principal };
    }

    /// <summary>Asks for the token the accepted request's outbound calls carry.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the provider has answered.</returns>
    public async Task CallAnotherHost(CancellationToken cancellationToken)
        => Forwarded = await new ForwardedCallerTokenProvider(new HttpContextAccessor { HttpContext = Request.ShouldNotBeNull() }, TokenIssuer(), Recheck())
            .GetAccessToken(cancellationToken);

    /// <summary>Starts acting with a role from the accepted request.</summary>
    /// <param name="roleName">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the service has answered.</returns>
    public async Task ActWith(string roleName, CancellationToken cancellationToken)
    {
        var role = new Mock<IRoleImplementationConfiguration>();
        role.SetupGet(r => r.Name).Returns(roleName);
        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get(roleName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IRoleImplementationConfiguration>.Success(role.Object));
        var grants = new Mock<IRoleGrants>();
        grants.Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success([]));
        var cookies = new Mock<ISessionCookieDelivery>();
        cookies.Setup(c => c.Set(It.IsAny<HttpContext>(), It.IsAny<IssuedToken>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                CookiesSet++;
                return GenericResult.Success();
            });
        var systemRoles = Mock.Of<ISystemRoleConfiguration>(s => s.IsPlatformAdmin(It.IsAny<System.Security.Claims.ClaimsPrincipal>()));

        Acted = await new SessionActing(Sessions(), cookies.Object, roles.Object, grants.Object, systemRoles, Recheck())
            .Act(Request.ShouldNotBeNull(), roleName, cancellationToken);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _writeCutOff.TrySetResult();
        _scope.Dispose();
        _services.Dispose();
        _rsa.Dispose();
    }

    private void Keep(IGenericResult<FlowResult> outcome, bool session)
    {
        Outcome = outcome;
        if (!outcome.IsSuccess)
            return;

        if (outcome.Value is FlowResult.Completed completed)
        {
            if (session)
                _session = completed.Token;
            else
                _token = completed.Token;
        }

        _resumeToken = outcome.Value switch
        {
            FlowResult.Suspended suspended => suspended.ResumeToken,
            FlowResult.Waiting waiting => waiting.ResumeToken,
            _ => _resumeToken,
        };
    }

    private AccessRecheck Recheck()
    {
        var settings = new Mock<IServerSettingConfigurationProvider>();
        settings.Setup(s => s.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            GenericResult<IServerSettingImplementationConfiguration>.Success(_checkSetting is { } stated
                ? Mock.Of<IServerSettingImplementationConfiguration>(row => row.IsActive && row.SettingValue == stated)
                : default!));
        return new AccessRecheck(Revocations, Mock.Of<IAuthenticationContextAccessor>(), settings.Object);
    }

    private JwtTokenIssuer TokenIssuer()
        => new(new JwtTokenIssuerConfiguration { Issuer = Issuer, Lifetime = TimeSpan.FromMinutes(15) }, _key.Object);

    private AuthenticationRunner Runner(AuthenticationFlow flow)
    {
        var steps = new NamedSteps()
            .Add("provider", new ScriptedStep([], [ContextElements.Subject, ContextElements.Claims], ExternalSignIn))
            .Add("resolve", new ScriptedStep([], [ContextElements.Subject, ContextElements.Principal], Resolve))
            .Add("claims", new ScriptedStep([ContextElements.Principal], [ContextElements.Claims], ReadAccess))
            .Add("wait", new ScriptedStep([], [], Wait))
            .Add("decide", new ScriptedStep([ContextElements.Principal], [ContextElements.Decision], Decide));
        return new AuthenticationRunner(
            new CountingAcrPolicy(), TokenIssuer(), Sessions(), _executions, new StaticFlowProvider(flow), steps.Lookup,
            Mock.Of<ITenantProvider>(), Mock.Of<ITenantAccess>(), _signIns, Recheck());
    }

    private AuthenticationFlow Flow(bool session)
    {
        List<string> names = ["resolve", "claims"];
        if (ExternalProviderFirst)
            names.Insert(0, "provider");
        if (WaitsAfterTheRead)
            names.Add("wait");
        names.Add("decide");

        return new AuthenticationFlow
        {
            Name = FlowName,
            Steps = FlowSteps.Named([.. names]),
            RequiredPermissions = [],
            Audience = TokenAudience,
            ExecutionLifetime = TimeSpan.FromMinutes(5),
            SessionServiceName = session ? SessionServiceName : null,
        };
    }

    // The provider is asked once: the first run sends the user there, and the resumed run takes what it answered.
    private Task<StepOutcome> ExternalSignIn(AuthenticationContext context, CancellationToken cancellationToken)
        => Task.FromResult<StepOutcome>(_executions.Suspensions == 0
            ? new StepOutcome.Challenge(new Uri("https://provider.test/sign-in"), "unused")
            : new StepOutcome.Contributed(new ContextContribution
            {
                Subject = SubjectOf(_signingIn),
                Claims = [new Claim { Type = "groups", Value = "readers", Source = ClaimSources.External }],
            }));

    private Task<StepOutcome> Resolve(AuthenticationContext context, CancellationToken cancellationToken)
        => Task.FromResult<StepOutcome>(new StepOutcome.Contributed(new ContextContribution
        {
            Subject = SubjectOf(_signingIn),
            Principal = new Principal { Id = _signingIn, TenantId = _tenantId },
        }));

    // Reads the access, and then lets the scenario's change land: after the read, before the issue.
    private async Task<StepOutcome> ReadAccess(AuthenticationContext context, CancellationToken cancellationToken)
    {
        var read = _access[context.Principal!.Id];
        if (_changedWhileRead is { } changed)
        {
            if (_writtenSlowly)
            {
                _holdNextCutOff = true;
                _slowChange = Change(changed, cancellationToken);
            }
            else
            {
                await Change(changed, cancellationToken);
            }
        }

        return new StepOutcome.Contributed(new ContextContribution
        {
            Claims = [new Claim { Type = ClaimDefinitions.perm.Name, Value = read, Source = ClaimSources.Local }],
        });
    }

    private Task<StepOutcome> Wait(AuthenticationContext context, CancellationToken cancellationToken)
        => Task.FromResult<StepOutcome>(_executions.Suspensions == 0
            ? new StepOutcome.Pending(TimeSpan.FromSeconds(1), "unused")
            : new StepOutcome.NotApplicable("the wait is over"));

    private static Task<StepOutcome> Decide(AuthenticationContext context, CancellationToken cancellationToken)
        => Task.FromResult<StepOutcome>(new StepOutcome.Contributed(new ContextContribution
        {
            Decision = new Decision { Permitted = true, Reason = "the account is active" },
        }));

    private static Subject SubjectOf(Guid userId)
        => new() { Issuer = "test", SubjectId = userId.ToString(), AuthenticatedAt = DateTimeOffset.UtcNow };

    private ISessionStore Sessions()
    {
        var sessions = new Mock<ISessionStore>();
        sessions.Setup(s => s.Create(SessionServiceName, FlowName, It.IsAny<IssuanceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string _, IssuanceRequest assertion, CancellationToken _) => Open(assertion));
        sessions.Setup(s => s.Act(It.IsAny<Guid>(), It.IsAny<IssuanceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, IssuanceRequest assertion, CancellationToken _) => Open(assertion));
        sessions.Setup(s => s.Use(It.IsAny<string>(), SessionServiceName, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string raw, string _, CancellationToken _) => GenericResult<SessionRecord>.Success(_sessions[raw]));
        return sessions.Object;
    }

    private IGenericResult<IssuedToken> Open(IssuanceRequest assertion)
    {
        var createdAt = DateTimeOffset.UtcNow;
        var raw = "session-" + Guid.NewGuid().ToString("N");
        _sessions[raw] = new SessionRecord
        {
            Id = Guid.CreateVersion7(createdAt),
            ServiceName = SessionServiceName,
            UserId = assertion.PrincipalId,
            CreatedAt = createdAt,
            AbsoluteExpiresAt = createdAt.AddHours(1),
            Assertion = assertion,
        };
        return GenericResult<IssuedToken>.Success(new IssuedToken
        {
            AccessToken = raw, TokenType = SessionRecord.TokenType, ExpiresAt = createdAt.AddHours(1),
        });
    }

    private Task<IGenericResult<AuthenticatedSession>> Authenticate(string raw, CancellationToken cancellationToken)
        => new SessionAuthenticator(Sessions(), Revocations)
            .Authenticate(raw, SessionServiceName, SessionAuthenticationType.SchemeNameFor(SessionServiceName), cancellationToken);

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

    // A token says when it was issued to the millisecond, so one issued in a cut-off's own millisecond is refused (FDW-5655).
    private async Task PastTheCutOffs(CancellationToken cancellationToken)
    {
        while (_cutOffs.Exists(row => row.RevokedAt.ToUnixTimeMilliseconds() >= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
            await Task.Delay(1, cancellationToken);
    }

    private IConfigurationGatewayProvider Database()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns(async (IDataCommand command, DataStoreTarget _, CancellationToken _) =>
            {
                var rows = (IEnumerable<UserTokenRevocationEntry>)((IDataCommandWithInput)command).InputData!;
                if (_holdNextCutOff)
                {
                    _holdNextCutOff = false;
                    await _writeCutOff.Task;
                }

                _cutOffs.AddRange(rows);
                return GenericResult<int>.Success(1);
            });
        gateway.Setup(g => g.Execute<IEnumerable<UserTokenRevocationEntry>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => EndingsUnreadable
                ? GenericResult<IEnumerable<UserTokenRevocationEntry>>.Failure(
                    new GenericMessage(MessageSeverity.Error, "the database did not answer", ReadFailureCode))
                : GenericResult<IEnumerable<UserTokenRevocationEntry>>.Success([.. _cutOffs.Where(row => Satisfies(row, command))]));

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

    /// <summary>A flow step that does what the scenario states.</summary>
    private sealed class ScriptedStep(
        IReadOnlyList<IContextElement> requires,
        IReadOnlyList<IContextElement> contributes,
        Func<AuthenticationContext, CancellationToken, Task<StepOutcome>> behaviour) : IAuthenticationStep
    {
        public string Name => "Scripted";

        public IReadOnlyList<IContextElement> Requires { get; } = requires;

        public IReadOnlyList<IContextElement> Contributes { get; } = contributes;

        public IReadOnlyList<string> AuthenticationMethods => [];

        public async Task<IGenericResult<StepOutcome>> Execute(
            AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default)
            => GenericResult<StepOutcome>.Success(await behaviour(context, cancellationToken));
    }

    /// <summary>Keeps a suspended flow as the database store does: its context in the shape that is serialized and read back.</summary>
    private sealed class SerializingExecutions : IAuthenticationExecutionStore
    {
        private readonly Dictionary<string, (ExecutionRecord Record, string Context)> _stored = new(StringComparer.Ordinal);

        public int Suspensions { get; private set; }

        public Task<IGenericResult<string>> Suspend(ExecutionRecord record, CancellationToken cancellationToken = default)
        {
            var token = $"resume-{++Suspensions}";
            _stored[token] = (record, JsonSerializer.Serialize(AuthenticationContextData.FromContext(record.Context)));
            return Task.FromResult(GenericResult<string>.Success(token));
        }

        public Task<IGenericResult<ExecutionRecord>> TryConsume(string resumeToken, CancellationToken cancellationToken = default)
        {
            _stored.Remove(resumeToken, out var held).ShouldBeTrue();
            var context = JsonSerializer.Deserialize<AuthenticationContextData>(held.Context)!.ToContext();
            context.IsSuccess.ShouldBeTrue(context.CurrentMessage);
            return Task.FromResult(GenericResult<ExecutionRecord>.Success(held.Record with { Context = context.Value! }));
        }
    }
}
