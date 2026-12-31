using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Endpoints;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.SystemRoleConfiguration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// FDW-9249: the sign-in flow routes require the platform administrator. A flow is in force for every tenant of the host, and the permission the routes
/// ask for (settings/server:write) is held by the Admin role of every tenant, so a tenant's administrator holds it too. Each route, made through the real
/// endpoint and the real <see cref="DefaultSystemRoleConfiguration"/>, refuses a caller who does not administer the platform with a coded 403 and calls
/// nothing; the platform administrator (the admin role while acting in the global tenant) passes.
/// </summary>
public sealed class AuthenticationFlowRoutesPlatformAdministratorTests
{
    private const string AdminRole = "Admin";
    private const string Flow = "signin:password";
    private const string RefusalNumber = "100240";
    private static readonly Guid CallerId = Guid.Parse("33333333-0000-0000-0000-000000000001");

    private static readonly AuthenticationFlowState State = new()
    {
        Name = Flow,
        IsEnabled = false,
        IsServing = false,
        AuthenticationMethods = ["pwd"],
        RequiredPermissions = [],
        CanChangeRequiredPermission = true,
    };

    private sealed class SwitchRoute(IAuthenticationFlowAdministration administration)
        : UpdateAuthenticationFlowEndpointBase(NullLogger<UpdateAuthenticationFlowEndpointBase>.Instance, administration);

    private sealed class RequireRoute(IAuthenticationFlowAdministration administration)
        : SetAuthenticationFlowPermissionEndpointBase(NullLogger<SetAuthenticationFlowPermissionEndpointBase>.Instance, administration);

    private sealed class DropRoute(IAuthenticationFlowAdministration administration)
        : RemoveAuthenticationFlowPermissionEndpointBase(NullLogger<RemoveAuthenticationFlowPermissionEndpointBase>.Instance, administration);

    // The caller as the token makes it: the admin role of the tenant the token was issued for, and the globalTenant claim only a token for the global tenant has.
    // A tenant administrator holds settings/server:write through the role, which is why the permission alone cannot tell the platform administrator.
    private static ClaimsPrincipal Caller(bool holdsAdminRole, bool actsInGlobalTenant)
    {
        List<Claim> claims = [new(ClaimDefinitions.sub.Name, CallerId.ToString("D"))];
        if (holdsAdminRole) claims.Add(new Claim(ClaimTypes.Role, AdminRole));
        if (actsInGlobalTenant) claims.Add(new Claim(ClaimDefinitions.globalTenant.Name, "true"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static ClaimsPrincipal TenantAdministrator => Caller(holdsAdminRole: true, actsInGlobalTenant: false);

    private static ClaimsPrincipal PlatformAdministrator => Caller(holdsAdminRole: true, actsInGlobalTenant: true);

    private static Action<DefaultHttpContext> Context(ClaimsPrincipal caller, Stream body) => context =>
    {
        context.User = caller;
        context.Response.Body = body;
        context.AddTestServices(services => services.AddSingleton<ISystemRoleConfiguration>(
            new DefaultSystemRoleConfiguration(new SystemRoleMappingConfiguration { AdminRoleName = AdminRole }, null)));
    };

    private static Mock<IAuthenticationFlowAdministration> Administration()
    {
        var administration = new Mock<IAuthenticationFlowAdministration>();
        administration.Setup(a => a.SetEnabled(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<AuthenticationFlowAdministrator>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AuthenticationFlowState>.Succeeded(State));
        administration.Setup(a => a.RequirePermission(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<AuthenticationFlowAdministrator>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AuthenticationFlowState>.Succeeded(State));
        administration.Setup(a => a.Open(It.IsAny<string>(), It.IsAny<AuthenticationFlowAdministrator>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AuthenticationFlowState>.Succeeded(State));
        return administration;
    }

    private static async Task<(int Status, string Body)> Switch(ClaimsPrincipal caller, Mock<IAuthenticationFlowAdministration> administration)
    {
        using var body = new MemoryStream();
        var route = Factory.Create<SwitchRoute>(Context(caller, body), administration.Object);
        await route.HandleAsync(new UpdateAuthenticationFlowRequest { Name = Flow, IsEnabled = false }, TestContext.Current.CancellationToken);
        return (route.HttpContext.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    private static async Task<(int Status, string Body)> Require(ClaimsPrincipal caller, Mock<IAuthenticationFlowAdministration> administration)
    {
        using var body = new MemoryStream();
        var route = Factory.Create<RequireRoute>(Context(caller, body), administration.Object);
        await route.HandleAsync(new SetAuthenticationFlowPermissionRequest { Name = Flow, Permission = "reports:read" }, TestContext.Current.CancellationToken);
        return (route.HttpContext.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    private static async Task<(int Status, string Body)> Drop(ClaimsPrincipal caller, Mock<IAuthenticationFlowAdministration> administration)
    {
        using var body = new MemoryStream();
        var route = Factory.Create<DropRoute>(Context(caller, body), administration.Object);
        await route.HandleAsync(new AuthenticationFlowRouteRequest { Name = Flow }, TestContext.Current.CancellationToken);
        return (route.HttpContext.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheSwitchRouteRequiresThePlatformAdministrator()
    {
        var administration = Administration();

        var (status, body) = await Switch(TenantAdministrator, administration);

        status.ShouldBe(403);
        body.ShouldContain(RefusalNumber);
        administration.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheRequirePermissionRouteRequiresThePlatformAdministrator()
    {
        var administration = Administration();

        var (status, body) = await Require(TenantAdministrator, administration);

        status.ShouldBe(403);
        body.ShouldContain(RefusalNumber);
        administration.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheDropPermissionRouteRequiresThePlatformAdministrator()
    {
        var administration = Administration();

        var (status, body) = await Drop(TenantAdministrator, administration);

        status.ShouldBe(403);
        body.ShouldContain(RefusalNumber);
        administration.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformAdministratorSwitchesAFlow()
    {
        var administration = Administration();

        var (status, _) = await Switch(PlatformAdministrator, administration);

        status.ShouldBe(200);
        administration.Verify(a => a.SetEnabled(Flow, false, It.Is<AuthenticationFlowAdministrator>(who => who.UserId == CallerId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformAdministratorRequiresAPermissionOnAFlow()
    {
        var administration = Administration();

        var (status, _) = await Require(PlatformAdministrator, administration);

        status.ShouldBe(200);
        administration.Verify(a => a.RequirePermission(Flow, "reports:read", It.Is<AuthenticationFlowAdministrator>(who => who.UserId == CallerId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformAdministratorDropsThePermissionOfAFlow()
    {
        var administration = Administration();

        var (status, _) = await Drop(PlatformAdministrator, administration);

        status.ShouldBe(200);
        administration.Verify(a => a.Open(Flow, It.Is<AuthenticationFlowAdministrator>(who => who.UserId == CallerId), It.IsAny<CancellationToken>()), Times.Once);
    }

    // Neither half of the platform administrator is enough alone: the admin role of a named tenant, and the global tenant without the role.
    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ACallerWhoIsNotBothTheAdminRoleAndTheGlobalTenantIsRefused(bool holdsAdminRole, bool actsInGlobalTenant)
    {
        var administration = Administration();

        var (status, body) = await Switch(Caller(holdsAdminRole, actsInGlobalTenant), administration);

        status.ShouldBe(403);
        body.ShouldContain(RefusalNumber);
        administration.VerifyNoOtherCalls();
    }
}
