using System;
using System.Collections.Generic;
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

/// <summary>What a first external sign-in writes, in which order, and which existing account it goes on with.</summary>
public sealed class ClaimMappedProvisionerTests
{
    private const string Username = "ana@example.org";

    private static readonly Guid RuleTenant = Guid.Parse("0a000000-0000-0000-0000-00000000000a");
    private static readonly Guid OtherTenant = Guid.Parse("0b000000-0000-0000-0000-00000000000b");

    private readonly Mock<IUserConfigurationProvider> _users = new();
    private readonly Mock<IUserRoleConfigurationProvider> _userRoles = new();
    private readonly Mock<IRoleConfigurationProvider> _roles = new();
    private readonly Mock<IExternalIdentityConfigurationProvider> _identities = new();
    private readonly Mock<IUserTenantConfigurationProvider> _userTenants = new();
    private readonly List<string> _written = [];
    private UserImplementationConfiguration? _account;
    private Result _membership = Result.Succeeded();
    private Result _roleGrant = Result.Succeeded();

    public ClaimMappedProvisionerTests()
    {
        var role = new Mock<IRoleImplementationConfiguration>();
        role.SetupGet(r => r.Name).Returns("Viewer");
        role.SetupGet(r => r.Id).Returns(Guid.NewGuid());
        _roles.Setup(r => r.Get("Viewer", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IRoleImplementationConfiguration>.Succeeded(role.Object));
        _users.Setup(u => u.Get(Username, It.IsAny<CancellationToken>())).ReturnsAsync(() => _account is null ? Result<IUserImplementationConfiguration>.NoValue() : Result<IUserImplementationConfiguration>.Succeeded(_account));
        _users
            .Setup(u => u.Save(It.IsAny<UserImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((UserImplementationConfiguration account, string _, string _, string _, CancellationToken _) =>
            {
                account.Id = Guid.NewGuid();
                _account = account;
                _written.Add("account");
            })
            .ReturnsAsync(Result.Succeeded());
        _userTenants
            .Setup(t => t.Save(It.IsAny<UserTenantImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Write("membership", _membership));
        _userRoles
            .Setup(r => r.Save(It.IsAny<UserRoleImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Write("role", _roleGrant));
        _identities
            .Setup(i => i.Save(It.IsAny<ExternalIdentityConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Write("binding", Result.Succeeded()));
    }

    [Fact]
    public async Task AFirstSignInWritesTheMembershipBeforeTheRolesAndTheBindingLast()
    {
        var provisioned = await Provision(grantsTenantAccess: true);

        provisioned.IsSuccess.ShouldBeTrue(provisioned.CurrentMessage);
        provisioned.ShouldHaveSucceeded().ShouldBe(_account.ShouldNotBeNull().Id);
        _written.ShouldBe(["account", "membership", "role", "binding"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAccountOfAnotherTenantWithTheUsernameIsRefusedAndNothingIsWritten(bool grantsTenantAccess)
    {
        _account = new UserImplementationConfiguration { Id = Guid.NewGuid(), Username = Username, TenantId = OtherTenant };

        var provisioned = await Provision(grantsTenantAccess);

        provisioned.IsFailure.ShouldBeTrue();
        provisioned.Messages.ShouldContain(message => message.Code == "EXTIDPROVISIONER-101000");
        _written.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAccountWithNoHomeTenantIsRefusedAndNothingIsWritten()
    {
        _account = new UserImplementationConfiguration { Id = Guid.NewGuid(), Username = Username };

        (await Provision(grantsTenantAccess: true)).IsFailure.ShouldBeTrue();

        _written.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAccountOfTheRulesTenantThatAnEarlierAttemptLeftIsFinished()
    {
        _account = new UserImplementationConfiguration { Id = Guid.NewGuid(), Username = Username, TenantId = RuleTenant };

        var provisioned = await Provision(grantsTenantAccess: true);

        provisioned.ShouldHaveSucceeded().ShouldBe(_account.Id);
        _written.ShouldBe(["membership", "role", "binding"]);
    }

    [Fact]
    public async Task AMembershipThatIsRefusedLeavesNoRoleAndNoBinding()
    {
        _membership = Failure.From(new GenericMessage("refused"));

        (await Provision(grantsTenantAccess: true)).IsFailure.ShouldBeTrue();

        _written.ShouldBe(["account"]);
    }

    [Fact]
    public async Task ARoleThatIsRefusedLeavesNoBindingSoTheNextSignInFinishesTheAccount()
    {
        _roleGrant = Failure.From(new GenericMessage("refused"));

        (await Provision(grantsTenantAccess: true)).IsFailure.ShouldBeTrue();
        _roleGrant = Result.Succeeded();
        (await Provision(grantsTenantAccess: true)).IsSuccess.ShouldBeTrue();

        _written.ShouldBe(["account", "membership", "membership", "role", "binding"]);
    }

    private Result Write(string row, Result answer)
    {
        if (answer.IsSuccess)
            _written.Add(row);

        return answer;
    }

    private Task<Result<Guid>> Provision(bool grantsTenantAccess)
    {
        var configuration = new ClaimMappedExternalIdentityProvisionerConfiguration { Name = "Staff" };
        configuration.Rules.Add(new ClaimMappedProvisioningRuleConfiguration
        {
            Name = "Everyone", ClaimType = "group", ClaimValue = "staff", Roles = "Viewer", UsernameClaimType = "email", TenantId = RuleTenant, GrantTenantAccess = grantsTenantAccess,
        });
        var provisioner = new ClaimMappedProvisioner(configuration, _users.Object, _userRoles.Object, _roles.Object, _identities.Object, _userTenants.Object, null);
        var person = new ClaimsPrincipal(new ClaimsIdentity([new Claim("group", "staff"), new Claim("email", Username)]));
        return provisioner.Provision("https://issuer.example.org", "subject-1", person, TestContext.Current.CancellationToken);
    }
}
