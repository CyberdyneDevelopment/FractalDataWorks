using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Endpoints;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-6830: the role endpoints answer a cancel as the HTTP cancel (499), not as a plain failure. GetRole reads the role's grants and the
/// permission catalogue; DeleteRole reads the holders and ends their sessions through RoleHolderSessions; SetRolePermissions asks whether the caller may
/// define the set and then replaces it.
/// </summary>
public sealed class AuthorizationEndpointCancelTests
{
    private const int CancelledStatus = 499;
    private static readonly Guid RoleId = Guid.Parse("bbbbbbbb-0000-0000-0000-0000000000a1");
    private static readonly Guid Holder = Guid.Parse("0a1b2c3d-0000-0000-0000-00000000000a");
    private static readonly Guid TenantId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static Mock<IRoleConfigurationProvider> FoundRole()
    {
        var role = new Mock<IRoleImplementationConfiguration>();
        role.SetupGet(r => r.Id).Returns(RoleId);
        role.SetupGet(r => r.Name).Returns("Analyst");
        role.SetupGet(r => r.TenantId).Returns(TenantId);
        role.SetupGet(r => r.IsTenantScoped).Returns(true);
        var roles = new Mock<IRoleConfigurationProvider>(MockBehavior.Strict);
        roles.Setup(r => r.Get("Analyst", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IRoleImplementationConfiguration>.Succeeded(role.Object));
        return roles;
    }

    // ----- GetRole -----

    private sealed class GetRole(IRoleConfigurationProvider roles, IPermissionConfigurationProvider permissions, IRolePermissionConfigurationProvider rolePermissions)
        : GetRoleEndpointBase(NullLogger<GetRoleEndpointBase>.Instance, roles, permissions, rolePermissions)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    [Fact]
    public async Task GettingARoleWhoseGrantsReadWasCancelledAnswersCancelled()
    {
        var rolePermissions = new Mock<IRolePermissionConfigurationProvider>(MockBehavior.Strict);
        rolePermissions.Setup(p => p.Find(It.IsAny<Func<IRolePermissionImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<IRolePermissionImplementationConfiguration>>());
        var endpoint = Factory.Create<GetRole>(ctx => { }, FoundRole().Object, new Mock<IPermissionConfigurationProvider>(MockBehavior.Strict).Object, rolePermissions.Object);

        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task GettingARoleWhosePermissionCatalogueReadWasCancelledAnswersCancelled()
    {
        var rolePermissions = new Mock<IRolePermissionConfigurationProvider>(MockBehavior.Strict);
        rolePermissions.Setup(p => p.Find(It.IsAny<Func<IRolePermissionImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IRolePermissionImplementationConfiguration>>.Succeeded([]));
        var permissions = new Mock<IPermissionConfigurationProvider>(MockBehavior.Strict);
        permissions.Setup(p => p.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IReadOnlyList<IPermissionImplementationConfiguration>>());
        var endpoint = Factory.Create<GetRole>(ctx => { }, FoundRole().Object, permissions.Object, rolePermissions.Object);

        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // ----- AssignUserRole (IGrantRule.CanGive) -----

    private sealed class AssignUserRole(IRoleConfigurationProvider roles, IUserRoleConfigurationProvider userRoles, IUserConfigurationProvider users)
        : AssignUserRoleEndpointBase(NullLogger<AssignUserRoleEndpointBase>.Instance, roles, userRoles, users)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    // A cancelled check of what the caller may give never goes on to grant (FDW-6067: IsFailure is false for a cancel).
    [Fact]
    public async Task AssigningARoleWhosePermissionCheckWasCancelledAnswersCancelledAndGrantsNothing()
    {
        var user = new Mock<IUserImplementationConfiguration>();
        user.SetupGet(u => u.Id).Returns(Holder);
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(Holder, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(user.Object));
        var rule = new Mock<IGrantRule>(MockBehavior.Strict);
        rule.Setup(r => r.CanGive(It.IsAny<IReadOnlyList<string>>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var assignment = new Mock<IUserRoleAssignment>(MockBehavior.Strict);
        var endpoint = Factory.Create<AssignUserRole>(
            ctx =>
            {
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim("sub", Guid.NewGuid().ToString()), new Claim("tenantId", Guid.NewGuid().ToString())], "test"));
                ctx.AddTestServices(s =>
                {
                    s.AddSingleton(rule.Object);
                    s.AddSingleton(assignment.Object);
                });
            },
            FoundRole().Object, new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict).Object, users.Object);

        await endpoint.HandleAsync(new AssignRoleRequest { IdOrName = Holder.ToString("D"), RoleName = "Analyst" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
        assignment.Verify(a => a.Assign(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ----- SetRolePermissions (IGrantRule.CanDefine and ReplacePermissions) -----

    private sealed class SetRolePermissions(
        IRolePermissionConfigurationProvider rolePermissions,
        IRoleConfigurationProvider roles,
        IPermissionConfigurationProvider permissions)
        : SetRolePermissionsEndpointBase(
            NullLogger<SetRolePermissionsEndpointBase>.Instance,
            rolePermissions,
            roles,
            permissions,
            Mock.Of<ISystemRoleConfiguration>(),
            new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<ITokenRevocationStore>(MockBehavior.Strict).Object)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    // The stores of the holders and of the revocations answer nothing (strict), so going on to end sessions after a cancel fails the test.
    private static SetRolePermissions SettingPermissions(IRolePermissionConfigurationProvider rolePermissions, Result mayDefine)
    {
        var permission = new Mock<IPermissionImplementationConfiguration>();
        permission.SetupGet(p => p.Id).Returns(Guid.Parse("cccccccc-0000-0000-0000-0000000000a1"));
        permission.SetupGet(p => p.Name).Returns("reports:read");
        var permissions = new Mock<IPermissionConfigurationProvider>(MockBehavior.Strict);
        permissions.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IPermissionImplementationConfiguration>>.Succeeded([permission.Object]));
        var rule = new Mock<IGrantRule>(MockBehavior.Strict);
        rule.Setup(r => r.CanDefine(It.IsAny<IReadOnlyList<string>>(), TenantId)).Returns(mayDefine);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current, Mock.Of<IAuthenticationContext>(c => c.ActiveTenantId == TenantId));
        return Factory.Create<SetRolePermissions>(
            ctx => ctx.AddTestServices(s =>
            {
                s.AddSingleton(rule.Object);
                s.AddSingleton(accessor.Object);
            }),
            rolePermissions, FoundRole().Object, permissions.Object);
    }

    [Fact]
    public async Task SettingPermissionsWhoseCheckOfTheCallerWasCancelledAnswersCancelledAndReplacesNothing()
    {
        var rolePermissions = new Mock<IRolePermissionConfigurationProvider>(MockBehavior.Strict);
        var endpoint = SettingPermissions(rolePermissions.Object, Cancelled());

        await endpoint.HandleAsync(new SetRolePermissionsRequest { Name = "Analyst", PermissionNames = ["reports:read"] }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
        rolePermissions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SettingPermissionsWhoseReplacementWasCancelledAnswersCancelledAndEndsNoSession()
    {
        var rolePermissions = new Mock<IRolePermissionConfigurationProvider>(MockBehavior.Strict);
        rolePermissions.Setup(p => p.Find(It.IsAny<Func<IRolePermissionImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IRolePermissionImplementationConfiguration>>.Succeeded([]));
        rolePermissions.Setup(p => p.ReplacePermissions(
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<IReadOnlyList<IRolePermissionImplementationConfiguration>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled());
        var endpoint = SettingPermissions(rolePermissions.Object, Result.Succeeded());

        await endpoint.HandleAsync(new SetRolePermissionsRequest { Name = "Analyst", PermissionNames = ["reports:read"] }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // ----- DeleteRole (RoleHolderSessions.Holders and End) -----

    private sealed class DeleteRole(IRoleConfigurationProvider roles, IUserRoleConfigurationProvider userRoles, ITokenRevocationStore revocations)
        : DeleteRoleEndpointBase(NullLogger<DeleteRoleEndpointBase>.Instance, roles, userRoles, revocations)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private static Action<DefaultHttpContext> Caller()
        => ctx =>
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "test"));
            var guard = new Mock<IPlatformAdministratorGuard>(MockBehavior.Strict);
            guard.Setup(g => g.CanDeleteRole(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

            // The caller acts in the tenant that owns the role, which a delete of a tenant's own role needs before anything is read (FDW-8504).
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupProperty(a => a.Current, Mock.Of<IAuthenticationContext>(c => c.ActiveTenantId == TenantId));
            ctx.AddTestServices(s =>
            {
                s.AddSingleton(guard.Object);
                s.AddSingleton(accessor.Object);
                s.AddSingleton(Mock.Of<ISystemRoleConfiguration>());
            });
        };

    [Fact]
    public async Task DeletingARoleWhoseHoldersReadWasCancelledAnswersCancelledAndDeletesNothing()
    {
        var userRoles = new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict);
        userRoles.Setup(p => p.Find(It.IsAny<Func<IUserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IReadOnlyList<IUserRoleImplementationConfiguration>>());
        var endpoint = Factory.Create<DeleteRole>(Caller(), FoundRole().Object, userRoles.Object, new Mock<ITokenRevocationStore>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task DeletingARoleWhoseSessionEndWasCancelledAnswersCancelled()
    {
        var userRoles = new Mock<IUserRoleConfigurationProvider>(MockBehavior.Strict);
        userRoles.Setup(p => p.Find(It.IsAny<Func<IUserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IUserRoleImplementationConfiguration>>.Succeeded([new UserRoleImplementationConfiguration { Id = Guid.NewGuid(), UserId = Holder.ToString("D"), RoleId = RoleId, IsCurrent = true }]));
        var roles = FoundRole();
        roles.Setup(r => r.Delete(RoleId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var revocations = new Mock<ITokenRevocationStore>(MockBehavior.Strict);
        revocations.Setup(r => r.RevokeAll(Holder, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<DeleteRole>(Caller(), roles.Object, userRoles.Object, revocations.Object);

        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }
}
