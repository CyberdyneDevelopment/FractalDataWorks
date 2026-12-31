using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-6830: a dependency that answers a cancel is not a failure of the seam above it. UserRoleAssignment, UserPermissions,
/// DefaultOrgAccessProvider, OrganizationRoles, OrganizationBootstrap, PlatformAdministratorGuard and TenantOrgAccessConfigurationProvider
/// each hand the cancel up whole: Status.IsFailure is false and the result code is the cancel's.
/// </summary>
public sealed class AuthorizationCancelTests
{
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Organization = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid Person = new("22222222-0000-0000-0000-000000000001");
    private static readonly Guid GlobalTenant = new("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid AdminRoleId = new("77777777-0000-0000-0000-000000000001");

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static Mock<TenantOrgAccessConfigurationProvider> Access() =>
        new(MockBehavior.Strict, Mock.Of<IConfigurationGatewayProvider>(), NullLogger<TenantOrgAccessConfigurationProvider>.Instance);

    // ----- UserRoleAssignment -----

    [Fact]
    public async Task AssigningARoleWhoseCatalogueReadWasCancelledPassesTheCancelUp()
    {
        var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get("Admin", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IRoleImplementationConfiguration>());
        var assignment = new UserRoleAssignment(roles.Object, new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict).Object, NullLogger<UserRoleAssignment>.Instance);

        var result = await assignment.Assign(Person, "Admin", Tenant, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task AssigningARoleWhoseHeldRolesReadWasCancelledPassesTheCancelUp()
    {
        var userRoles = new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict);
        userRoles.Setup(p => p.Find(It.IsAny<Func<UserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<UserRoleImplementationConfiguration>>());
        var assignment = new UserRoleAssignment(FoundRole().Object, userRoles.Object, NullLogger<UserRoleAssignment>.Instance);

        var result = await assignment.Assign(Person, "Admin", Tenant, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task AssigningARoleWhoseGrantSaveWasCancelledPassesTheCancelUp()
    {
        var userRoles = new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict);
        userRoles.Setup(p => p.Find(It.IsAny<Func<UserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<UserRoleImplementationConfiguration>>.Succeeded([]));
        userRoles.Setup(p => p.Save(It.IsAny<UserRoleImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());
        var assignment = new UserRoleAssignment(FoundRole().Object, userRoles.Object, NullLogger<UserRoleAssignment>.Instance);

        var result = await assignment.Assign(Person, "Admin", Tenant, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    private static Mock<IRoleConfigurationProvider> FoundRole()
    {
        var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get("Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IRoleImplementationConfiguration>.Succeeded(new RoleImplementationConfiguration { IsTenantScoped = true, Id = AdminRoleId, Name = "Admin" }));
        return roles;
    }

    // ----- UserPermissions -----

    [Fact]
    public async Task EffectivePermissionsWhoseGrantsReadWasCancelledPassTheCancelUp()
    {
        var grants = new Mock<IUserPermissionGrants>(MockBehavior.Strict);
        grants.Setup(g => g.Get(Person, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IReadOnlyList<UserPermissionGrant>>());
        var permissions = new UserPermissions(
            grants.Object,
            new AuthenticationContextAccessor(),
            NullLogger<UserPermissions>.Instance,
            new Mock<IOrgAccessProvider>(MockBehavior.Strict).Object);

        var result = await permissions.Get(Person.ToString(), Tenant, null, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    // ----- TenantOrgAccessConfigurationProvider and DefaultOrgAccessProvider -----

    private static TenantOrgAccessConfigurationProvider CancelledGateway()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Cancelled<IConfigurationGateway>());
        return new TenantOrgAccessConfigurationProvider(gateways.Object, NullLogger<TenantOrgAccessConfigurationProvider>.Instance);
    }

    [Fact]
    public async Task AGrantReadWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var result = await CancelledGateway().Get(Person, Tenant, Organization, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AMembershipReadWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var result = await CancelledGateway().Get(Person, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AnOrganizationMembersReadWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var result = await CancelledGateway().Members(Tenant, Organization, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task ReplacingAccessRowsWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var result = await CancelledGateway().Replace(Person, Tenant, Organization, "Finance", ["datasets:read"], TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task ClearingAccessRowsWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var result = await CancelledGateway().Clear(Person, Tenant, Organization, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task AGrantReadCancelledAtTheStoreCommandPassesTheCancelUp()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.DataStores).Returns(Array.Empty<Fdw.Data.Abstractions.IDataStore>());
        gateway.Setup(g => g.Execute<IEnumerable<TenantOrgAccessConfiguration>>(
                It.IsAny<Fdw.Commands.Data.Abstractions.IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IEnumerable<TenantOrgAccessConfiguration>>());
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var provider = new TenantOrgAccessConfigurationProvider(gateways.Object, NullLogger<TenantOrgAccessConfigurationProvider>.Instance);

        var result = await provider.Get(Person, Tenant, Organization, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AnOrgAccessQueryCancelledInItsProviderPassesTheCancelUp()
    {
        var provider = Access();
        provider.Setup(p => p.Get(Person, Tenant, Organization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<TenantOrgAccessConfiguration>>());

        var result = await new DefaultOrgAccessProvider(provider.Object, NullLogger<DefaultOrgAccessProvider>.Instance)
            .Get(Person, Tenant, Organization, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    // ----- OrganizationRoles -----

    private static (OrganizationRoles Service, Mock<IOrganizationRoleConfigurationProvider> Roles, Mock<TenantOrgAccessConfigurationProvider> Access) OrganizationRolesRig()
    {
        var scope = new Mock<IOrganizationScope>(MockBehavior.Strict);
        scope.Setup(s => s.TenantOf(It.IsAny<string>(), Organization, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        var roles = new Mock<IOrganizationRoleConfigurationProvider>(MockBehavior.Strict);
        var access = Access();
        var service = new OrganizationRoles(scope.Object, roles.Object, access.Object, new Mock<IGrantRule>(MockBehavior.Strict).Object, NullLogger<OrganizationRoles>.Instance);
        return (service, roles, access);
    }

    [Fact]
    public async Task ListingRolesWhoseCatalogueReadWasCancelledPassesTheCancelUp()
    {
        var (service, roles, _) = OrganizationRolesRig();
        // The list reads every role through the provider's one query (FDW-8147).
        roles.Setup(r => r.Get(It.IsAny<DomainQuery>(), ConfigurationLevels.Children, ConfigurationReadOptions.Whole, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<ConfigurationPage<IOrganizationRoleImplementationConfiguration>>());

        var result = await service.List(Organization, null, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task GettingARoleWhoseCatalogueReadWasCancelledPassesTheCancelUp()
    {
        var (service, roles, _) = OrganizationRolesRig();
        roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>());

        var result = await service.Get(Organization, "Finance", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    private static OrganizationRoleImplementationConfiguration Held() => new()
    {
        Name = $"{Organization}:Finance",
        OrganizationId = Organization,
        RoleName = "Finance",
        Permissions = [new OrganizationRolePermissionConfiguration { PermissionName = "datasets:read" }],
    };

    private static OrganizationRoles OrganizationRolesAllowing(
        Mock<IOrganizationRoleConfigurationProvider> roles, Mock<TenantOrgAccessConfigurationProvider> access)
    {
        var scope = new Mock<IOrganizationScope>(MockBehavior.Strict);
        scope.Setup(s => s.TenantOf(It.IsAny<string>(), Organization, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        var grantRule = new Mock<IGrantRule>(MockBehavior.Strict);
        grantRule.Setup(g => g.CanDefine(It.IsAny<IReadOnlyList<string>>(), Tenant)).Returns(Result.Succeeded());
        return new OrganizationRoles(scope.Object, roles.Object, access.Object, grantRule.Object, NullLogger<OrganizationRoles>.Instance);
    }

    [Fact]
    public async Task DefiningARoleWhoseSaveWasCancelledPassesTheCancelUp()
    {
        var roles = new Mock<IOrganizationRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Succeeded([]));
        roles.Setup(r => r.Save(It.IsAny<OrganizationRoleImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());

        var result = await OrganizationRolesAllowing(roles, Access()).Define(Organization, "Finance", null, ["datasets:read"], TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task RedefiningARoleWhoseHolderRefreshWasCancelledPassesTheCancelUp()
    {
        var roles = new Mock<IOrganizationRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Succeeded([Held()]));
        roles.Setup(r => r.Update(It.IsAny<OrganizationRoleImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var access = Access();
        access.Setup(a => a.Members(Tenant, Organization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<TenantOrgAccessConfiguration>>.Succeeded([new TenantOrgAccessConfiguration { UserId = Person, TenantId = Tenant, OrgId = Organization, RoleName = "Finance", PermissionName = "datasets:read" }]));
        access.Setup(a => a.Replace(Person, Tenant, Organization, "Finance", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());

        var result = await OrganizationRolesAllowing(roles, access).Redefine(Organization, "Finance", null, ["datasets:read"], TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    // ----- OrganizationBootstrap -----

    private static (OrganizationBootstrap Service, Mock<IOrganizationRoleConfigurationProvider> Roles, Mock<TenantOrgAccessConfigurationProvider> Access) BootstrapRig()
    {
        var roles = new Mock<IOrganizationRoleConfigurationProvider>(MockBehavior.Strict);
        var access = Access();
        var service = new OrganizationBootstrap(roles.Object, access.Object, new Mock<IGrantRule>(MockBehavior.Strict).Object, NullLogger<OrganizationBootstrap>.Instance);
        return (service, roles, access);
    }

    private static OrganizationRoleImplementationConfiguration Finance(Guid organization) => new()
    {
        Name = $"{organization}:Finance",
        OrganizationId = organization,
        RoleName = "Finance",
        Permissions = [new OrganizationRolePermissionConfiguration { PermissionName = "datasets:read" }],
    };

    [Fact]
    public async Task CopyingRolesWhoseRoleSaveWasCancelledPassesTheCancelUp()
    {
        var (_, roles, _) = BootstrapRig();
        roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Succeeded([Finance(Organization)]));
        roles.Setup(r => r.Save(It.IsAny<OrganizationRoleImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());
        var grantRule = new Mock<IGrantRule>(MockBehavior.Strict);
        grantRule.Setup(g => g.CanDefine(It.IsAny<IReadOnlyList<string>>(), Tenant)).Returns(Result.Succeeded());
        var withRule = new OrganizationBootstrap(roles.Object, Access().Object, grantRule.Object, NullLogger<OrganizationBootstrap>.Instance);

        var result = await withRule.CopyRoles(Tenant, Organization, Guid.NewGuid(), TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task ClearingAnOrganizationWhoseRoleDeleteWasCancelledPassesTheCancelUp()
    {
        var (service, roles, access) = BootstrapRig();
        access.Setup(a => a.Members(Tenant, Organization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<TenantOrgAccessConfiguration>>.Succeeded([]));
        roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Succeeded([new OrganizationRoleImplementationConfiguration { Name = $"{Organization}:Finance", OrganizationId = Organization, RoleName = "Finance" }]));
        roles.Setup(r => r.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await service.Clear(Tenant, Organization, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    // ----- PlatformAdministratorGuard -----

    private static ITenant GlobalTenantRow()
    {
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(GlobalTenant);
        tenant.SetupGet(t => t.IsGlobal).Returns(true);
        return tenant.Object;
    }

    private static PlatformAdministratorGuard Guard(
        Result<IEnumerable<ITenant>> tenantsRead,
        Mock<IRoleConfigurationProvider>? roles = null,
        Mock<IUserRoleConfigurationProvider>? userRoles = null)
    {
        var systemRoles = new Mock<ISystemRoleConfiguration>();
        systemRoles.SetupGet(s => s.AdminRoleName).Returns("Admin");
        var tenants = new Mock<ITenantProvider>(MockBehavior.Strict);
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>())).ReturnsAsync(tenantsRead);
        return new PlatformAdministratorGuard(
            systemRoles.Object,
            tenants.Object,
            (roles ?? new Mock<IRoleConfigurationProvider>(MockBehavior.Strict)).Object,
            (userRoles ?? new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict)).Object,
            NullLogger<PlatformAdministratorGuard>.Instance);
    }

    [Fact]
    public async Task ACancelledTenantsReadPassesTheCancelUpFromTheLastAdministratorCheck()
    {
        var guard = Guard(Cancelled<IEnumerable<ITenant>>());

        var result = await guard.CanRemove(Person, "Admin", GlobalTenant, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task ACancelledAdministratorRoleReadPassesTheCancelUpFromTheRoleDeleteCheck()
    {
        var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get("Admin", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IRoleImplementationConfiguration>());
        var guard = Guard(Result<IEnumerable<ITenant>>.Succeeded([GlobalTenantRow()]), roles);

        var result = await guard.CanDeleteRole("Admin", TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }

    [Fact]
    public async Task ACancelledAdministratorsReadPassesTheCancelUpFromTheLastAdministratorCheck()
    {
        var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get("Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IRoleImplementationConfiguration>.Succeeded(new RoleImplementationConfiguration { IsTenantScoped = true, Id = AdminRoleId, Name = "Admin", TenantId = GlobalTenant }));
        var userRoles = new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict);
        userRoles.Setup(p => p.Find(It.IsAny<Func<UserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<UserRoleImplementationConfiguration>>());
        var guard = Guard(Result<IEnumerable<ITenant>>.Succeeded([GlobalTenantRow()]), roles, userRoles);

        var result = await guard.CanRemove(Person, "Admin", GlobalTenant, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result);
    }
}
