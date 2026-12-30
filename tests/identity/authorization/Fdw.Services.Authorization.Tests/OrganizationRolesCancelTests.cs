using System;
using System.Collections.Generic;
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
/// FDW-7125: a cancel at a step of <see cref="OrganizationRoles"/> reaches the caller as cancelled, never as WriteFailed, and nothing
/// is written after the cancelled step. The stand-ins are strict: a call the code was not meant to make throws.
/// </summary>
public sealed class OrganizationRolesCancelTests
{
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private sealed class Rig
    {
        public Mock<IOrganizationScope> Scope { get; } = new(MockBehavior.Strict);

        public Mock<IOrganizationRoleConfigurationProvider> Roles { get; } = new(MockBehavior.Strict);

        public Mock<TenantOrgAccessConfigurationProvider> Access { get; } =
            new(MockBehavior.Strict, Mock.Of<IConfigurationGatewayProvider>(), NullLogger<TenantOrgAccessConfigurationProvider>.Instance);

        public Mock<IGrantRule> GrantRule { get; } = new(MockBehavior.Strict);

        public Rig()
        {
            Scope.Setup(s => s.TenantOf(It.IsAny<string>(), Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
            GrantRule.Setup(g => g.CanDefine(It.IsAny<IReadOnlyList<string>>(), Tenant)).Returns(Result.Succeeded());
        }

        public OrganizationRoles Service() => new(Scope.Object, Roles.Object, Access.Object, GrantRule.Object, NullLogger<OrganizationRoles>.Instance);

        public void Holds(IOrganizationRoleImplementationConfiguration? role)
            => Roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Succeeded(role is null ? [] : [role]));

        public void NobodyHolds()
            => Access.Setup(a => a.Members(Tenant, Finance, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyList<TenantOrgAccessConfiguration>>.Succeeded([]));
    }

    private static OrganizationRoleImplementationConfiguration Role(string name) => new()
    {
        Name = $"{Finance}:{name}", OrganizationId = Finance, RoleName = name, Permissions = [new OrganizationRolePermissionConfiguration { PermissionName = "datasets:read" }],
    };

    [Fact]
    public async Task ACancelledDeletePassesUpAsCancelled()
    {
        var rig = new Rig();
        rig.Holds(Role("Reviewer"));
        rig.NobodyHolds();
        rig.Roles.Setup(r => r.Delete($"{Finance}:Reviewer", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await rig.Service().Delete(Finance, "Reviewer", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledSaveWhenDefiningPassesUpAsCancelledAndNobodyIsRefreshed()
    {
        var rig = new Rig();
        rig.Holds(null);
        rig.Roles.Setup(r => r.Save(It.IsAny<OrganizationRoleImplementationConfiguration>(), "OrganizationRole", "OrganizationRole", $"{Finance}:Reviewer", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());

        var result = await rig.Service().Define(Finance, "Reviewer", null, ["datasets:read"], TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledReadOfTheHoldersWhenRedefiningPassesUpAsCancelled()
    {
        var rig = new Rig();
        rig.Holds(Role("Reviewer"));
        rig.Roles.Setup(r => r.Update(It.IsAny<OrganizationRoleImplementationConfiguration>(), "OrganizationRole", "OrganizationRole", $"{Finance}:Reviewer", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        rig.Access.Setup(a => a.Members(Tenant, Finance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<TenantOrgAccessConfiguration>>());

        var result = await rig.Service().Redefine(Finance, "Reviewer", null, ["datasets:read"], TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledScopeCheckWhenReadingARolePassesUpAsCancelledAndNothingIsRead()
    {
        var rig = new Rig();
        rig.Scope.Setup(s => s.TenantOf(OrganizationRights.Read, Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<Guid>());

        var result = await rig.Service().Get(Finance, "Reviewer", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
