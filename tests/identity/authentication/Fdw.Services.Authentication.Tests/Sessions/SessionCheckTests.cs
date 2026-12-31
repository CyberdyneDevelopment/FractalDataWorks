using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Security.Encryption;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Sessions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.TokenManagers.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Authentication.Tests.Sessions;

/// <summary>A check of a session answers as a use of it does, and writes nothing, so a session that is only checked goes idle.</summary>
public sealed class SessionCheckTests
{
    private const string Service = "Console";
    private const string Presented = "raw-session-id";

    private readonly Mock<IConfigurationGateway> _database = new();
    private readonly Mock<ITokenRevocationStore> _revocations = new();
    private readonly SessionEntity _session = new()
    {
        Id = Guid.CreateVersion7(),
        ServiceName = Service,
        FlowName = "Login",
        UserId = Guid.CreateVersion7(),
        ClaimsData = [1],
        IdleTimeoutSeconds = 3600,
        CreatedAt = DateTimeOffset.UtcNow.AddHours(-2),
        LastSeenAt = DateTimeOffset.UtcNow.AddMinutes(-50),
        IdleExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10),
        AbsoluteExpiresAt = DateTimeOffset.UtcNow.AddHours(8),
    };

    private int _writes;
    private bool _unreadable;

    public SessionCheckTests()
    {
        _database.Setup(g => g.Execute<IEnumerable<SessionEntity>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _unreadable
                ? Failure.From(new GenericMessage(MessageSeverity.Error, "the database did not answer", "MSSQL-70001"))
                : Result<IEnumerable<SessionEntity>>.Succeeded([_session]));
        _database.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _writes++;
                return Result<int>.Succeeded(1);
            });
        _revocations.Setup(r => r.IsRevoked(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Succeeded(false));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACheckOfALiveSessionAnswersItsPrincipalAndWritesNothing()
    {
        var held = await Authenticator().Check(Presented, Service, "Session", TestContext.Current.CancellationToken);

        held.IsSuccess.ShouldBeTrue(held.CurrentMessage);
        held.ShouldHaveSucceeded().Principal.Identity.ShouldNotBeNull().IsAuthenticated.ShouldBeTrue();
        _writes.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AUseOfTheSameSessionStillMovesItsIdleEnd()
    {
        var used = await Authenticator().Authenticate(Presented, Service, "Session", TestContext.Current.CancellationToken);

        used.IsSuccess.ShouldBeTrue(used.CurrentMessage);
        _writes.ShouldBe(1);
    }

    [Theory]
    [InlineData("idle")]
    [InlineData("revoked")]
    [InlineData("asleep")]
    [InlineData("expired")]
    [InlineData("another service")]
    [InlineData("every session ended")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACheckOfASessionThatDoesNotStandIsRefusedAsEnded(string why)
    {
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        var changes = new Dictionary<string, Action>(StringComparer.Ordinal)
        {
            ["idle"] = () => _session.IdleExpiresAt = past,
            ["revoked"] = () => _session.RevokedAt = past,
            ["asleep"] = () => _session.AsleepAt = past,
            ["expired"] = () => _session.AbsoluteExpiresAt = past,
            ["another service"] = () => _session.ServiceName = "Other",
            ["every session ended"] = () => _revocations
                .Setup(r => r.IsRevoked(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<bool>.Succeeded(true)),
        };
        changes[why]();

        var refused = await Authenticator().Check(Presented, Service, "Session", TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        SessionRefusals.IsEnded(refused).ShouldBeTrue();
        _writes.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASessionThatCannotBeReadIsRefusedAndNotSaidToHaveEnded()
    {
        _unreadable = true;

        var refused = await Authenticator().Check(Presented, Service, "Session", TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        SessionRefusals.IsEnded(refused).ShouldBeFalse();
    }

    private SessionAuthenticator Authenticator()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(_database.Object));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var encryption = new Mock<IEncryptionCommandExecutor>();
        encryption.Setup(e => e.Execute(It.IsAny<DecryptCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<byte[]>.Succeeded(JsonSerializer.SerializeToUtf8Bytes(new IssuanceRequest
            {
                PrincipalId = _session.UserId,
                TenantId = Guid.CreateVersion7(),
                Audience = "console",
                Scopes = [],
                AuthenticationMethods = ["pwd"],
            })));
        var flows = new Mock<IAuthenticationFlowProvider>();
        flows.Setup(f => f.Get("Login", It.IsAny<CancellationToken>())).ReturnsAsync(Result<AuthenticationFlow>.Succeeded(new AuthenticationFlow
        {
            Name = "Login",
            Steps = [],
            RequiredPermissions = [],
            Audience = "console",
            ExecutionLifetime = TimeSpan.FromMinutes(5),
            SecretManagerName = "Secrets",
            SecretKeyName = "SessionKey",
        }));
        var store = new DatabaseSessionStore(
            gateways.Object, accessor.Object, encryption.Object, flows.Object, Mock.Of<IServerSettingConfigurationProvider>(), TimeSpan.FromMinutes(1));
        return new SessionAuthenticator(store, _revocations.Object);
    }
}
