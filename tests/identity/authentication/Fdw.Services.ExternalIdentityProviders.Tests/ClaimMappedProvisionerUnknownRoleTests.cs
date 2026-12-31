using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.ExternalIdentityProviders.ClaimMapped;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.ExternalIdentityProviders.Tests;

/// <summary>
/// A provisioning rule whose role is not in the store is refused with a message, not with an exception (FDW-10709), and never answered as done (FDW-10754).
/// </summary>
public sealed class ClaimMappedProvisionerUnknownRoleTests
{
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARuleWithARoleThatIsNotThereIsRefused()
    {
        var none = await Provision(Result<IRoleImplementationConfiguration>.NoValue());
        var missing = await Provision(Failure.From(new GenericMessage(MessageSeverity.Error, "no such row", "TEST-31001")));

        none.IsFailure.ShouldBeTrue();
        none.CurrentMessage.ShouldNotBeNull().ShouldContain("Ghost");
        missing.IsFailure.ShouldBeTrue();
        missing.CurrentMessage.ShouldNotBeNull().ShouldContain("Ghost");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARoleThatCannotBeReadKeepsTheReadsFailure()
    {
        var result = await Provision(Failure.From(new GenericMessage("the store is down")));

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("the store is down");
    }

    private static async Task<Result<Guid>> Provision(Result<IRoleImplementationConfiguration> role)
    {
        var tenant = Guid.NewGuid();
        var account = new Mock<IUserImplementationConfiguration>();
        account.SetupGet(user => user.Id).Returns(Guid.NewGuid());
        account.SetupGet(user => user.TenantId).Returns(tenant);
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get("ada", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(account.Object));
        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get("Ghost", It.IsAny<CancellationToken>())).ReturnsAsync(role);
        var provisioner = new ClaimMappedProvisioner(
            new ClaimMappedExternalIdentityProvisionerConfiguration
            {
                Name = "mapped",
                Rules =
                [
                    new ClaimMappedProvisioningRuleConfiguration
                    {
                        Name = "staff", ClaimType = "group", ClaimValue = "staff", Roles = "Ghost", UsernameClaimType = "username", TenantId = tenant,
                    },
                ],
            },
            users.Object,
            new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict).Object,
            roles.Object,
            new Mock<IExternalIdentityConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<IUserTenantConfigurationProvider>(MockBehavior.Strict).Object,
            authContextAccessor: null);

        return await provisioner.Provision(
            "https://corp.example", "subject-1",
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("group", "staff"), new Claim("username", "ada")], "test")),
            TestContext.Current.CancellationToken);
    }
}
