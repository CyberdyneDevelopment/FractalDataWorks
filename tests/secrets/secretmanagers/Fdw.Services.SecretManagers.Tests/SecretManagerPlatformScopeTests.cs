using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.SecretManagers.Tests;

/// <summary>
/// FDW-9246 (Release-Supervisor's ruling): the platform's own secret managers are rows of the system tenant, which only the system context reads. A platform
/// administrator's read of a manager by name runs in the platform's scope; any other caller's runs in its own session, where the tenant row policy shows no
/// system-tenant manager. The scope ends with the route.
/// </summary>
public sealed class SecretManagerPlatformScopeTests
{
    private sealed class GetProbe(ISecretManagerConfigurationProvider provider, IDescriptionReader descriptions)
        : GetSecretManagerEndpointBase(provider, descriptions, NullLogger<GetSecretManagerEndpointBase>.Instance);

    private sealed class DeleteProbe(ISecretManagerConfigurationProvider provider)
        : DeleteSecretManagerEndpointBase(provider, NullLogger<DeleteSecretManagerEndpointBase>.Instance);

    private static (AuthenticationContextAccessor Accessor, IAuthenticationContext Own) Session()
    {
        var own = new Mock<IAuthenticationContext>();
        own.SetupGet(c => c.IsSystemContext).Returns(false);
        own.SetupGet(c => c.IsAuthenticated).Returns(true);
        return (new AuthenticationContextAccessor { Current = own.Object }, own.Object);
    }

    private static Action<DefaultHttpContext> Caller(bool platformAdministrator, IAuthenticationContextAccessor accessor) => ctx =>
    {
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "caller")], "test"));
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(platformAdministrator);
        ctx.AddTestServices(services => services.AddSingleton(roles.Object).AddSingleton(accessor));
    };

    // The provider records whether the session it was asked in was the system context, and answers that no manager has the name.
    private static Mock<ISecretManagerConfigurationProvider> Recording(AuthenticationContextAccessor accessor, List<bool> asked)
    {
        var provider = new Mock<ISecretManagerConfigurationProvider>();
        provider.Setup(p => p.Get("MsSqlSecrets", It.IsAny<CancellationToken>()))
            .Callback(() => asked.Add(accessor.Current?.IsSystemContext == true))
            .ReturnsAsync(GenericResult<ISecretManagerImplementationConfiguration>.Success(null!));
        return provider;
    }

    [Fact]
    public async Task APlatformAdministratorReadsAManagerByNameInThePlatformsScope()
    {
        var (accessor, own) = Session();
        var asked = new List<bool>();
        var endpoint = Factory.Create<GetProbe>(Caller(true, accessor), Recording(accessor, asked).Object, Mock.Of<IDescriptionReader>());

        await endpoint.HandleAsync(new GetSecretManagerRequest { Name = "MsSqlSecrets" }, TestContext.Current.CancellationToken);

        asked.ShouldBe([true]);
        accessor.Current.ShouldBeSameAs(own);
    }

    [Fact]
    public async Task ACallerWhoIsNotAPlatformAdministratorReadsAManagerByNameInItsOwnSession()
    {
        var (accessor, own) = Session();
        var asked = new List<bool>();
        var endpoint = Factory.Create<GetProbe>(Caller(false, accessor), Recording(accessor, asked).Object, Mock.Of<IDescriptionReader>());

        await endpoint.HandleAsync(new GetSecretManagerRequest { Name = "MsSqlSecrets" }, TestContext.Current.CancellationToken);

        asked.ShouldBe([false]);
        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
        accessor.Current.ShouldBeSameAs(own);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeleteReadsTheManagerInTheScopeTheCallerIsDecidedFor(bool platformAdministrator)
    {
        var (accessor, own) = Session();
        var asked = new List<bool>();
        var endpoint = Factory.Create<DeleteProbe>(Caller(platformAdministrator, accessor), Recording(accessor, asked).Object);

        await endpoint.HandleAsync(new DeleteSecretManagerRequest { Name = "MsSqlSecrets" }, TestContext.Current.CancellationToken);

        asked.ShouldBe([platformAdministrator]);
        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
        accessor.Current.ShouldBeSameAs(own);
    }
}
