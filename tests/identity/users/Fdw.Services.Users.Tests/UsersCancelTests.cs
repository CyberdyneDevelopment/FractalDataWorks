using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Credentials.Abstractions;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Clients.Models;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Fdw.Services.Users.Services;
using Fdw.Services.Users.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests;

/// <summary>
/// FDW-6830: checking the administrator of a new tenant or organization, and checking a password, hand a dependency's cancel up whole
/// (Status.IsFailure false, result code 10010), never as "administrator not found", "not a member" or "the lookup failed".
/// </summary>
public sealed class UsersCancelTests
{
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Administrator = new("22222222-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly NewOrganizationWorkspace DefaultWorkspace = new(new Guid("55555555-0000-0000-0000-000000000001"));
    private static readonly NewOrganization NewLegal = new(Tenant, "Legal", "legal", DefaultWorkspace)
    {
        Administrator = new NewOrganizationAdministrator(Administrator, "Administrator", Finance),
    };
    private static readonly NewTenant Beta = new("Beta", "beta", null, null, "Normal", "main", DefaultWorkspace)
    {
        Administrator = new NewTenantAdministrator(Administrator, "Admin"),
    };

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // ----- AdministratorOfOrganization -----

    private static AdministratorOfOrganization OrganizationPart(Mock<IUserConfigurationProvider> users, Mock<ITenantAccess> access, Mock<IOrganizationConfigurationProvider> provider)
        => new(
            provider.Object,
            new Mock<IOrganizationBootstrap>(MockBehavior.Strict).Object,
            users.Object,
            access.Object,
            NullLogger<AdministratorOfOrganization>.Instance);

    private static Mock<IUserConfigurationProvider> FoundUser()
    {
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(Mock.Of<IUserImplementationConfiguration>()));
        return users;
    }

    [Fact]
    public async Task CheckingANewOrganizationWhoseAdministratorReadWasCancelledPassesTheCancelUp()
    {
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IUserImplementationConfiguration>());
        var part = OrganizationPart(users, new Mock<ITenantAccess>(MockBehavior.Strict), new Mock<IOrganizationConfigurationProvider>(MockBehavior.Strict));

        var result = await part.Check(NewLegal, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task CheckingANewOrganizationWhoseMembershipCheckWasCancelledPassesTheCancelUp()
    {
        var access = new Mock<ITenantAccess>(MockBehavior.Strict);
        access.Setup(t => t.ValidateTenantAccess(Tenant, Administrator.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<bool>());
        var part = OrganizationPart(FoundUser(), access, new Mock<IOrganizationConfigurationProvider>(MockBehavior.Strict));

        var result = await part.Check(NewLegal, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task CheckingANewOrganizationWhoseTemplateReadWasCancelledPassesTheCancelUp()
    {
        var access = new Mock<ITenantAccess>(MockBehavior.Strict);
        access.Setup(t => t.ValidateTenantAccess(Tenant, Administrator.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(true));
        var provider = new Mock<IOrganizationConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IOrganizationImplementationConfiguration>());
        var part = OrganizationPart(FoundUser(), access, provider);

        var result = await part.Check(NewLegal, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    // ----- AdministratorOfTenant -----

    [Fact]
    public async Task CheckingANewTenantWhoseAdministratorReadWasCancelledPassesTheCancelUp()
    {
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IUserImplementationConfiguration>());
        var part = new AdministratorOfTenant(
            users.Object,
            new Mock<IUserTenantConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<IGrantRule>(MockBehavior.Strict).Object,
            new Mock<IUserRoleAssignment>(MockBehavior.Strict).Object,
            NullLogger<AdministratorOfTenant>.Instance);

        var result = await part.Check(Beta, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    // ----- UserCredentialService -----

    private static UserCredentialService Credentials(ICredentialServiceProvider provider, IUserConfigurationProvider users)
    {
        var configuration = new UsersServiceImplementationConfiguration
        {
            CredentialServiceName = "Vault",
            PasswordHashAlgorithm = "Pbkdf2",
            Name = "UsersService",
            Id = Guid.CreateVersion7(),
        };
        return new UserCredentialService(
            provider,
            ConfigurationStore.UsersService(configuration).Provider,
            users,
            new AuthenticationContextAccessor(),
            NullLogger<UserCredentialService>.Instance);
    }

    [Fact]
    public async Task VerifyingAPasswordWhoseCredentialServiceLookupWasCancelledPassesTheCancelUp()
    {
        var provider = new Mock<ICredentialServiceProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(It.IsAny<CredentialServiceRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<ICredentialService>());
        var service = Credentials(provider.Object, new Mock<IUserConfigurationProvider>(MockBehavior.Strict).Object);

        var result = await service.Verify(Administrator, "Password", "secret", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task VerifyingAPasswordWhoseUserSecurityReadWasCancelledPassesTheCancelUp()
    {
        var provider = new Mock<ICredentialServiceProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(It.IsAny<CredentialServiceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICredentialService>.Succeeded(new Mock<ICredentialService>(MockBehavior.Strict).Object));
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IUserImplementationConfiguration>());
        var service = Credentials(provider.Object, users.Object);

        var result = await service.Verify(Administrator, "Password", "secret", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    // ----- CreateUserEndpointBase -----

    private sealed class CreateUser(IUserConfigurationProvider users, IUserTenantConfigurationProvider tenants, IRoleConfigurationProvider roles)
        : CreateUserEndpointBase<CreateUserRequest>(
            NullLogger<CreateUserEndpointBase<CreateUserRequest>>.Instance,
            users,
            tenants,
            new Mock<Fdw.Services.Authorization.IUserRoleConfigurationProvider>(MockBehavior.Strict).Object,
            roles,
            new Mock<IUserCredentialService>(MockBehavior.Strict).Object,
            new Mock<IExternalIdentityConfigurationProvider>(MockBehavior.Strict).Object)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private static Action<DefaultHttpContext> Caller()
        => ctx =>
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(Fdw.Claims.Abstractions.ClaimDefinitions.tenantId.Name, Tenant.ToString())], "test"));
            var grantRule = new Mock<IGrantRule>(MockBehavior.Strict);
            grantRule.Setup(r => r.CanGive(It.IsAny<System.Collections.Generic.IReadOnlyList<string>>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Succeeded());
            var issuers = new Mock<IExternalIssuerCatalog>(MockBehavior.Strict);
            issuers.Setup(i => i.Read(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ExternalIssuerSet>.Succeeded(new ExternalIssuerSet([Issuer], true)));
            ctx.AddTestServices(s => s.AddSingleton(grantRule.Object).AddSingleton(issuers.Object));
        };

    private static Mock<IUserConfigurationProvider> NewAccount()
    {
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get("newhire", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IUserImplementationConfiguration>.NoValue());
        users.Setup(u => u.Save(It.IsAny<UserImplementationConfiguration>(), "Users", "Users", "newhire", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        return users;
    }

    private const string Issuer = "https://issuer.example";

    // An external method: each cancel comes before any method is created, and the kinds of API key are options of a package these tests do not load.
    private static CreateUserRequest ExternalAccount(params string[] roles) => new()
    {
        Username = "newhire",
        SignInMethods = new SignInMethodsRequest { External = new ExternalSignInMethod { Issuer = Issuer } },
        Roles = roles,
    };

    [Fact]
    public async Task CreatingAnAccountWhoseMembershipWriteWasCancelledAnswersCancelled()
    {
        var tenants = new Mock<IUserTenantConfigurationProvider>(MockBehavior.Strict);
        tenants.Setup(t => t.Save(It.IsAny<UserTenantImplementationConfiguration>(), "UserTenants", "UserTenants", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<CreateUser>(Caller(), NewAccount().Object, tenants.Object, new Mock<IRoleConfigurationProvider>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(ExternalAccount(), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
    }

    [Fact]
    public async Task CreatingAnAccountWhoseRoleReadWasCancelledAnswersCancelled()
    {
        var tenants = new Mock<IUserTenantConfigurationProvider>(MockBehavior.Strict);
        tenants.Setup(t => t.Save(It.IsAny<UserTenantImplementationConfiguration>(), "UserTenants", "UserTenants", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get("Analyst", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IRoleImplementationConfiguration>());
        var endpoint = Factory.Create<CreateUser>(Caller(), NewAccount().Object, tenants.Object, roles.Object);

        await endpoint.HandleAsync(ExternalAccount("Analyst"), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
    }
}
