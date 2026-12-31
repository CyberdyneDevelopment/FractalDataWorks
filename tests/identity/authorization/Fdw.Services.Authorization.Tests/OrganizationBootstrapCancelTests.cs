using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-7125: a cancel at any step of <see cref="OrganizationBootstrap"/> reaches the caller as cancelled, never as ReadFailed or
/// WriteFailed, and nothing is written after the cancelled step. The stand-ins are strict: a call the code was not meant to make throws.
/// </summary>
public sealed class OrganizationBootstrapCancelTests
{
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid Legal = new("44444444-0000-0000-0000-000000000009");
    private static readonly Guid Jo = new("22222222-0000-0000-0000-000000000001");

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static OrganizationRoleImplementationConfiguration Role(Guid organization, string name, params string[] permissions) => new()
    {
        Name = $"{organization}:{name}",
        OrganizationId = organization,
        RoleName = name,
        Permissions = [.. permissions.Select(permission => new OrganizationRolePermissionConfiguration { PermissionName = permission })],
    };

    private sealed class Rig
    {
        public Mock<IOrganizationRoleConfigurationProvider> Roles { get; } = new(MockBehavior.Strict);

        public Mock<TenantOrgAccessConfigurationProvider> Access { get; } =
            new(MockBehavior.Strict, Mock.Of<IConfigurationGatewayProvider>(), NullLogger<TenantOrgAccessConfigurationProvider>.Instance);

        public Mock<IGrantRule> GrantRule { get; } = new(MockBehavior.Strict);

        public Rig() => GrantRule.Setup(g => g.CanDefine(It.IsAny<IReadOnlyList<string>>(), Tenant)).Returns(Result.Succeeded());

        public OrganizationBootstrap Service() => new(Roles.Object, Access.Object, GrantRule.Object, NullLogger<OrganizationBootstrap>.Instance);

        public void RolesRead(params IOrganizationRoleImplementationConfiguration[] stored)
            => Roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Succeeded(stored));

        public void MembersRead(params Guid[] people)
            => Access.Setup(a => a.Members(Tenant, Finance, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyList<TenantOrgAccessConfiguration>>.Succeeded([.. people.Select(person => new TenantOrgAccessConfiguration { UserId = person, TenantId = Tenant, OrgId = Finance, RoleName = "Administrator", PermissionName = "organizations:read" })]));
    }

    private static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledReadOfTheRolesToCopyPassesUpAsCancelledAndNothingIsSaved()
    {
        var rig = new Rig();
        rig.Roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>());

        var result = await rig.Service().CopyRoles(Tenant, Finance, Legal, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result.WithoutValue());
    }

    [Fact]
    public async Task ACancelledSaveOfACopiedRolePassesUpAsCancelledAndNoFurtherRoleIsSaved()
    {
        var rig = new Rig();
        rig.RolesRead(Role(Finance, "Administrator", "organizations:read"), Role(Finance, "Member", "organizations:read"));
        rig.Roles.Setup(r => r.Save(It.IsAny<OrganizationRoleImplementationConfiguration>(), "OrganizationRole", "OrganizationRole", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());

        var result = await rig.Service().CopyRoles(Tenant, Finance, Legal, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result.WithoutValue());
        rig.Roles.Verify(r => r.Save(It.IsAny<OrganizationRoleImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ACancelledReadOfTheRolesWhenGivingARolePassesUpAsCancelledAndNothingIsReplaced()
    {
        var rig = new Rig();
        rig.Roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>());

        var result = await rig.Service().GiveRole(Tenant, Finance, Jo, "Administrator", TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result.WithoutValue());
    }

    [Fact]
    public async Task ACancelledReplaceOfThePersonsAccessPassesUpAsCancelled()
    {
        var rig = new Rig();
        rig.RolesRead(Role(Finance, "Administrator", "organizations:read"));
        rig.Access.Setup(a => a.Replace(Jo, Tenant, Finance, "Administrator", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());

        var result = await rig.Service().GiveRole(Tenant, Finance, Jo, "Administrator", TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result.WithoutValue());
    }

    [Fact]
    public async Task ACancelledReadOfTheMembersWhenClearingPassesUpAsCancelledAndNothingIsRemoved()
    {
        var rig = new Rig();
        rig.Access.Setup(a => a.Members(Tenant, Finance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<TenantOrgAccessConfiguration>>());

        var result = await rig.Service().Clear(Tenant, Finance, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result);
    }

    [Fact]
    public async Task ACancelledRemovalOfAPersonsAccessWhenClearingPassesUpAsCancelledAndNoRoleIsDeleted()
    {
        var rig = new Rig();
        rig.MembersRead(Jo);
        rig.Access.Setup(a => a.Clear(Jo, Tenant, Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await rig.Service().Clear(Tenant, Finance, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result);
    }

    [Fact]
    public async Task ACancelledReadOfTheRolesWhenClearingPassesUpAsCancelledAndNoRoleIsDeleted()
    {
        var rig = new Rig();
        rig.MembersRead();
        rig.Roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>());

        var result = await rig.Service().Clear(Tenant, Finance, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result);
    }

    [Fact]
    public async Task ACancelledDeleteOfARoleWhenClearingPassesUpAsCancelledAndNoFurtherRoleIsDeleted()
    {
        var rig = new Rig();
        rig.MembersRead();
        rig.RolesRead(Role(Finance, "Administrator"), Role(Finance, "Member"));
        rig.Roles.Setup(r => r.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await rig.Service().Clear(Tenant, Finance, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result);
        rig.Roles.Verify(r => r.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
