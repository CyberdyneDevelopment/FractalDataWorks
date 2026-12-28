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

/// <summary>The starting roles and first administrator of a new organization (FDW-1758): refused before anything is made when the person or the organization to copy does not stand.</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class AdministratorOfOrganizationTests
{
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid OtherTenant = new("11111111-0000-0000-0000-000000000002");
    private static readonly Guid Administrator = new("22222222-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid Legal = new("44444444-0000-0000-0000-000000000009");

    private readonly Mock<IOrganizationConfigurationProvider> _organizations = new();
    private readonly Mock<IOrganizationBootstrap> _bootstrap = new();
    private readonly Mock<IUserConfigurationProvider> _users = new();
    private readonly Mock<ITenantAccess> _access = new();

    public AdministratorOfOrganizationTests()
    {
        _users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Success(Mock.Of<IUserImplementationConfiguration>()));
        _access.Setup(t => t.ValidateTenantAccess(Tenant, Administrator.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<bool>.Success(true));
        Template(Tenant);
        _bootstrap.Setup(b => b.CopyRoles(Tenant, Finance, Legal, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<OrganizationRoleView>>.Success([new OrganizationRoleView("Administrator", null, true, ["organizations:write"])]));
        _bootstrap.Setup(b => b.GiveRole(Tenant, Legal, Administrator, "Administrator", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<OrganizationMemberChange>.Success(new OrganizationMemberChange(null, "Administrator")));
        _bootstrap.Setup(b => b.Clear(Tenant, Legal, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
    }

    private void Template(Guid tenant)
        => _organizations.Setup(p => p.Get(Finance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IOrganizationImplementationConfiguration>.Success(Mock.Of<IOrganizationImplementationConfiguration>(o => o.Id == Finance && o.TenantId == tenant)));

    private AdministratorOfOrganization Part => new(_organizations.Object, _bootstrap.Object, _users.Object, _access.Object);

    private static NewOrganization NewLegal(string role = "Administrator")
        => new(Tenant, "Legal", "legal", new NewOrganizationWorkspace(Administrator)) { Administrator = new NewOrganizationAdministrator(Administrator, role, Finance) };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheRolesAreCopiedAndThePersonIsGivenTheRole()
    {
        var made = await Part.Make(NewLegal(), Legal, Token);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        _bootstrap.Verify(b => b.CopyRoles(Tenant, Finance, Legal, It.IsAny<CancellationToken>()), Times.Once);
        _bootstrap.Verify(b => b.GiveRole(Tenant, Legal, Administrator, "Administrator", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task APersonOfTheTenantAndAnOrganizationOfTheTenantPassTheCheck()
        => (await Part.Check(NewLegal(), Token)).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task ARequestThatNamesNoRoleIsRefused(string role)
        => (await Part.Check(NewLegal(role), Token)).IsFailure.ShouldBeTrue();

    [Fact]
    public async Task APersonWithNoAccountIsRefused()
    {
        _users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Success(null!));

        (await Part.Check(NewLegal(), Token)).CurrentMessage.ShouldNotBeNull().ShouldContain("has no account");
    }

    [Fact]
    public async Task AnAccountWhoseReadFailsKeepsTheReadsOwnFailure()
    {
        _users.Setup(u => u.Get(Administrator, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Failure(new GenericMessage("the store is down")));

        (await Part.Check(NewLegal(), Token)).CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task APersonWhoMayNotActInTheTenantIsRefused()
    {
        _access.Setup(t => t.ValidateTenantAccess(Tenant, Administrator.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<bool>.Success(false));

        (await Part.Check(NewLegal(), Token)).CurrentMessage.ShouldNotBeNull().ShouldContain("is not a member of tenant");
    }

    [Fact]
    public async Task AMembershipThatCannotBeReadKeepsItsOwnFailure()
    {
        _access.Setup(t => t.ValidateTenantAccess(Tenant, Administrator.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Failure(new GenericMessage("the store is down")));

        (await Part.Check(NewLegal(), Token)).CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task AnOrganizationToCopyThatDoesNotExistIsRefused()
    {
        _organizations.Setup(p => p.Get(Finance, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IOrganizationImplementationConfiguration>.Success(null!));

        (await Part.Check(NewLegal(), Token)).CurrentMessage.ShouldNotBeNull().ShouldContain("does not exist");
    }

    [Fact]
    public async Task AnOrganizationToCopyThatCannotBeReadKeepsItsOwnReason()
    {
        _organizations.Setup(p => p.Get(Finance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IOrganizationImplementationConfiguration>.Failure(new GenericMessage("the store is down")));

        (await Part.Check(NewLegal(), Token)).CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task AnOrganizationToCopyOfAnotherTenantIsRefused()
    {
        Template(OtherTenant);

        (await Part.Check(NewLegal(), Token)).CurrentMessage.ShouldNotBeNull().ShouldContain("belongs to another tenant");
    }

    [Fact]
    public async Task RolesThatCannotBeCopiedGiveNobodyARole()
    {
        _bootstrap.Setup(b => b.CopyRoles(Tenant, Finance, Legal, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<OrganizationRoleView>>.Failure(new GenericMessage("not copied")));

        (await Part.Make(NewLegal(), Legal, Token)).CurrentMessage.ShouldBe("not copied");
        _bootstrap.Verify(b => b.GiveRole(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemovingItClearsTheRolesAndMembersOfTheOrganization()
    {
        (await Part.Remove(NewLegal(), Legal, Token)).IsSuccess.ShouldBeTrue();
        _bootstrap.Verify(b => b.Clear(Tenant, Legal, It.IsAny<CancellationToken>()), Times.Once);
    }
}
