using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Services;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests;

/// <summary>The first administrator of a new tenant (FDW-1578): refused before anything is made when the person or the role does not stand, made a member holding the role, and removed again.</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class AdministratorOfTenantTests
{
    private static readonly Guid Administrator = new("22222222-0000-0000-0000-000000000001");
    private static readonly Guid Made = new("11111111-0000-0000-0000-000000000009");
    private static readonly string Membership = $"{Administrator}:{Made}";

    private readonly Mock<IUserConfigurationProvider> _users = new();
    private readonly Mock<IUserTenantConfigurationProvider> _memberships = new();
    private readonly Mock<IGrantRule> _grantRule = new();
    private readonly Mock<IUserRoleAssignment> _roles = new();

    public AdministratorOfTenantTests()
    {
        _users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Success(Mock.Of<IUserImplementationConfiguration>()));
        _grantRule.Setup(g => g.CanGiveInNewTenant(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _memberships.Setup(m => m.Save(It.IsAny<UserTenantImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        _memberships.Setup(m => m.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _roles.Setup(r => r.Assign(Administrator, "Admin", Made, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
    }

    private AdministratorOfTenant Part => new(_users.Object, _memberships.Object, _grantRule.Object, _roles.Object);

    private static NewTenant Beta(string role = "Admin") => new("Beta", "beta", null, null, "Normal", "main", new NewOrganizationWorkspace(Administrator)) { Administrator = new NewTenantAdministrator(Administrator, role) };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePersonIsMadeAMemberHoldingTheRole()
    {
        var made = await Part.Make(Beta(), Made, Token);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        _memberships.Verify(m => m.Save(
            It.Is<UserTenantImplementationConfiguration>(c => c.UserId == Administrator && c.TenantId == Made && !c.IsDefault),
            "UserTenants", "UserTenants", Membership, It.IsAny<CancellationToken>()), Times.Once);
        _roles.Verify(r => r.Assign(Administrator, "Admin", Made, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task APersonWithAnAccountAndARoleTheCallerMayGivePassTheCheck()
        => (await Part.Check(Beta(), Token)).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task ARequestThatNamesNoRoleIsRefused(string role)
        => (await Part.Check(Beta(role), Token)).IsFailure.ShouldBeTrue();

    [Fact]
    public async Task APersonWithNoAccountIsRefused()
    {
        _users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Success(null!));

        var allowed = await Part.Check(Beta(), Token);

        allowed.IsFailure.ShouldBeTrue();
        allowed.CurrentMessage.ShouldNotBeNull().ShouldContain("has no account");
    }

    // FDW-5271, the FDW-7144 pattern: a read that failed is not answered as "no account".
    [Fact]
    public async Task APersonWhoseReadFailedIsAnsweredWithThatFailure()
    {
        _users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Failure(new GenericMessage("the store is down")));

        (await Part.Check(Beta(), Token)).CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ARoleTheCallerMayNotGiveIsRefused()
    {
        _grantRule.Setup(g => g.CanGiveInNewTenant(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Failure(new GenericMessage("you lack users:write")));

        (await Part.Check(Beta(), Token)).CurrentMessage.ShouldBe("you lack users:write");
    }

    [Fact]
    public async Task AMembershipThatCannotBeSavedGivesNoRole()
    {
        _memberships.Setup(m => m.Save(It.IsAny<UserTenantImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new GenericMessage("not saved")));

        (await Part.Make(Beta(), Made, Token)).CurrentMessage.ShouldBe("not saved");
        _roles.Verify(r => r.Assign(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemovingItDeletesTheMembershipThatWasSaved()
    {
        _memberships.Setup(m => m.Get(Membership, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IUserTenantImplementationConfiguration>.Success(new UserTenantImplementationConfiguration { Name = Membership }));

        (await Part.Remove(Beta(), Made, Token)).IsSuccess.ShouldBeTrue();
        _memberships.Verify(m => m.Delete(Membership, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RemovingItWhenNoMembershipWasSavedIsASuccessAndDeletesNothing()
    {
        _memberships.Setup(m => m.Get(Membership, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IUserTenantImplementationConfiguration>.Success(null!));

        (await Part.Remove(Beta(), Made, Token)).IsSuccess.ShouldBeTrue();
        _memberships.Verify(m => m.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
