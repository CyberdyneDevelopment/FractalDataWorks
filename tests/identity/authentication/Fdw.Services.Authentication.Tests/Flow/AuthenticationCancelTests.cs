using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Security.Encryption;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Execution;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Authentication.Sessions;
using Fdw.Services.Authentication.Validation;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// FDW-6830: the sign-in flow's own reads and writes pass a dependency's cancel up whole (Status.IsFailure false, result code 10010), never as
/// "flow unreadable", "execution not resumable", "flow not found", "role unknown" or "role grants unreadable".
/// </summary>
public sealed class AuthenticationCancelTests
{
    private static readonly Guid Administrator = new("7e7e7e7e-0000-0000-0000-000000000001");
    private static readonly AuthenticationFlowAdministrator SignedIn = new() { UserId = Administrator, AuthenticationMethods = ["pwd"] };

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // ----- AuthenticationFlowProvider -----

    [Fact]
    public async Task LoadingFlowsWhoseRowReadWasCancelledPassesTheCancelUp()
    {
        var rows = new Mock<IAuthenticationFlowConfigurationProvider>(MockBehavior.Strict);
        rows.Setup(r => r.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IReadOnlyList<IAuthenticationFlowImplementationConfiguration>>());
        var provider = new AuthenticationFlowProvider(rows.Object, new AuthenticationContextAccessor(), _ => null, NullLogger<AuthenticationFlowProvider>.Instance);

        var result = await provider.LoadAndValidate(TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    // ----- AuthenticationRunner -----

    [Fact]
    public async Task ResumingAFlowWhoseFlowReadWasCancelledPassesTheCancelUp()
    {
        var executions = new Mock<IAuthenticationExecutionStore>(MockBehavior.Strict);
        executions.Setup(e => e.TryConsume("resume-token", It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<ExecutionRecord>.Succeeded(new ExecutionRecord { Id = Guid.NewGuid(), FlowName = "password-session", Context = new AuthenticationContext(), CurrentStepIndex = 0, ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5) }));
        var flows = new Mock<IAuthenticationFlowProvider>(MockBehavior.Strict);
        flows.Setup(f => f.Get("password-session", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<AuthenticationFlow>());
        var runner = new AuthenticationRunner(
            new Mock<IAcrPolicy>(MockBehavior.Strict).Object,
            new Mock<ITokenIssuer>(MockBehavior.Strict).Object,
            new Mock<ISessionStore>(MockBehavior.Strict).Object,
            executions.Object,
            flows.Object,
            _ => null,
            new Mock<ITenantProvider>(MockBehavior.Strict).Object,
            new Mock<ITenantAccess>(MockBehavior.Strict).Object,
            new Mock<ISignInLog>(MockBehavior.Strict).Object,
            new NothingEndedRecheck(),
            NullLogger<AuthenticationRunner>.Instance);

        var result = await runner.Resume("resume-token", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    // ----- DatabaseExecutionStore -----

    [Fact]
    public async Task ConsumingAResumeTokenWhoseUpdateWasCancelledPassesTheCancelUp()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.DataStores).Returns(Array.Empty<Fdw.Data.Abstractions.IDataStore>());
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<int>());
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var store = new DatabaseExecutionStore(
            gateways.Object,
            new AuthenticationContextAccessor(),
            new Mock<IEncryptionCommandExecutor>(MockBehavior.Strict).Object,
            new Mock<IAuthenticationFlowProvider>(MockBehavior.Strict).Object,
            NullLogger<DatabaseExecutionStore>.Instance);

        var result = await store.TryConsume("resume-token", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    // ----- AuthenticationFlowAdministration -----

    private static AuthenticationFlowAdministration Administration(
        Mock<IAuthenticationFlowConfigurationProvider> rows,
        Mock<IPermissionConfigurationProvider>? permissions = null,
        Mock<IRolePermissionConfigurationProvider>? rolePermissions = null)
        => new(
            rows.Object,
            new Mock<IAuthenticationFlowProvider>(MockBehavior.Strict).Object,
            // A cancelled read answers before any flow's description is read (FDW-6208 added the reader).
            new Mock<IDescriptionReader>(MockBehavior.Strict).Object,
            (permissions ?? new Mock<IPermissionConfigurationProvider>(MockBehavior.Strict)).Object,
            (rolePermissions ?? new Mock<IRolePermissionConfigurationProvider>(MockBehavior.Strict)).Object,
            new Mock<ITenantResolver>(MockBehavior.Strict).Object,
            new Mock<IUserPermissions>(MockBehavior.Strict).Object,
            new AuthenticationContextAccessor(),
            _ => null,
            () => [],
            NullLogger<AuthenticationFlowAdministration>.Instance);

    [Fact]
    public async Task ListingFlowsWhoseRowReadWasCancelledPassesTheCancelUp()
    {
        var rows = new Mock<IAuthenticationFlowConfigurationProvider>(MockBehavior.Strict);
        // The listing reads every flow through the provider's one query (FDW-8147).
        rows.Setup(r => r.Get(It.IsAny<DomainQuery>(), ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<ConfigurationPage<IAuthenticationFlowImplementationConfiguration>>());

        var result = await Administration(rows).Get(TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task LimitingAFlowWhoseRoleGrantsReadWasCancelledPassesTheCancelUp()
    {
        var permission = new Mock<IPermissionImplementationConfiguration>();
        permission.SetupGet(p => p.Id).Returns(Guid.NewGuid());
        permission.SetupGet(p => p.Name).Returns("flows:use");
        var permissions = new Mock<IPermissionConfigurationProvider>(MockBehavior.Strict);
        permissions.Setup(p => p.Get(It.IsAny<int>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<IReadOnlyList<IPermissionImplementationConfiguration>>.Succeeded([permission.Object]));
        var rolePermissions = new Mock<IRolePermissionConfigurationProvider>(MockBehavior.Strict);
        rolePermissions.Setup(r => r.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IReadOnlyList<IRolePermissionImplementationConfiguration>>());

        var result = await Administration(new Mock<IAuthenticationFlowConfigurationProvider>(MockBehavior.Strict), permissions, rolePermissions)
            .RequirePermission("password-session", "flows:use", SignedIn, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    // ----- SessionActing -----

    [Fact]
    public async Task ActingWithARoleWhoseRoleReadWasCancelledPassesTheCancelUp()
    {
        var session = new SessionRecord
        {
            Id = Guid.CreateVersion7(),
            ServiceName = "ConsoleSession",
            UserId = Administrator,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            AbsoluteExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            Assertion = new IssuanceRequest
            {
                PrincipalId = Administrator,
                TenantId = Guid.NewGuid(),
                Audience = "reference-api",
                Scopes = ["api"],
                AuthenticationMethods = ["pwd"],
                ValidUntil = DateTimeOffset.UtcNow.AddHours(1),
                Claims = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    [ClaimDefinitions.perm.Name] = ["read:things"],
                    [ClaimDefinitions.roles.Name] = ["Operator"],
                },
            },
        };
        var identity = new ClaimsIdentity(
            SessionPrincipal.Claims(session), SessionAuthenticationType.SchemeNameFor("ConsoleSession"), ClaimDefinitions.sub.Name, ClaimDefinitions.roles.Name);
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get("Analyst", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IRoleImplementationConfiguration>());
        var acting = new SessionActing(
            new Mock<ISessionStore>(MockBehavior.Strict).Object,
            new Mock<ISessionCookieDelivery>(MockBehavior.Strict).Object,
            roles.Object,
            new Mock<IRoleGrants>(MockBehavior.Strict).Object,
            new Mock<ISystemRoleConfiguration>(MockBehavior.Strict).Object,
            new NothingEndedRecheck(),
            NullLogger<SessionActing>.Instance);

        var result = await acting.Act(context, "Analyst", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }
}
