using System;
using System.Security.Claims;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>
/// FDW-9246 (Release-Supervisor's ruling): a route whose subject is the platform's own rows reads and writes them in the platform's scope for a platform
/// administrator and in the caller's own session for every other caller, decided by the one test the reservation of a secret reference makes (FDW-9223).
/// </summary>
public sealed class PlatformAdministratorScopeTests
{
    private const string RouteText = "GET /secret-managers";

    private static ClaimsPrincipal Caller() => new(new ClaimsIdentity([new Claim("sub", "caller")], "test"));

    private static Mock<ISystemRoleConfiguration> Roles(bool platformAdministrator)
    {
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(platformAdministrator);
        return roles;
    }

    private static (AuthenticationContextAccessor Accessor, IAuthenticationContext Own) Session()
    {
        var own = new Mock<IAuthenticationContext>();
        own.SetupGet(c => c.IsSystemContext).Returns(false);
        own.SetupGet(c => c.IsAuthenticated).Returns(true);
        var accessor = new AuthenticationContextAccessor { Current = own.Object };
        return (accessor, own.Object);
    }

    [Fact]
    public void APlatformAdministratorWorksInThePlatformsScopeUntilTheScopeEnds()
    {
        var (accessor, own) = Session();

        using (var scope = PlatformAdministratorScope.Enter(RouteText, Caller(), Roles(true).Object, accessor, NullLogger<PlatformAdministratorScopeTests>.Instance))
        {
            scope.ShouldNotBeNull();
            accessor.Current.ShouldNotBeNull();
            accessor.Current.IsSystemContext.ShouldBeTrue();
        }

        accessor.Current.ShouldBeSameAs(own);
    }

    [Fact]
    public void ACallerWhoIsNotAPlatformAdministratorKeepsItsOwnSession()
    {
        var (accessor, own) = Session();

        using (var scope = PlatformAdministratorScope.Enter(RouteText, Caller(), Roles(false).Object, accessor, NullLogger<PlatformAdministratorScopeTests>.Instance))
        {
            scope.ShouldBeNull();
            accessor.Current.ShouldBeSameAs(own);
        }

        accessor.Current.ShouldBeSameAs(own);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheScopeAndTheReservationAskTheSameTestOfTheSameCaller(bool platformAdministrator)
    {
        var (accessor, _) = Session();
        var roles = Roles(platformAdministrator);
        var caller = Caller();

        using var scope = PlatformAdministratorScope.Enter(RouteText, caller, roles.Object, accessor, NullLogger<PlatformAdministratorScopeTests>.Instance);

        (scope is not null).ShouldBe(SecretReferenceRoute.IsPlatformAdministrator(caller, roles.Object));
        roles.Verify(r => r.IsPlatformAdmin(caller), Times.Exactly(2));
    }

    [Fact]
    public void AWriteForTheOwnerOfTheChangedRowWorksForThatTenantAndEnds()
    {
        var (accessor, own) = Session();
        var owner = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD");

        using (PlatformAdministratorScope.EnterOwnedBy("PATCH /secret-managers/{Name}", accessor, owner, NullLogger<PlatformAdministratorScopeTests>.Instance))
        {
            accessor.Current.ShouldNotBeNull();
            accessor.Current.IsSystemContext.ShouldBeTrue();
            accessor.Current.ActiveTenantId.ShouldBe(owner);
        }

        accessor.Current.ShouldBeSameAs(own);
    }

    [Fact]
    public void TheDecisionLogLinesCarryTheirCodes()
    {
        SecurityEndpointLog<PlatformAdministratorScopeTests>.PlatformScopeEntered(NullLogger<PlatformAdministratorScopeTests>.Instance, RouteText).Code.ShouldBe("RESTENDPOINTS-11050");
        SecurityEndpointLog<PlatformAdministratorScopeTests>.CallerScopeKept(NullLogger<PlatformAdministratorScopeTests>.Instance, RouteText).Code.ShouldBe("RESTENDPOINTS-11051");
        SecurityEndpointLog<PlatformAdministratorScopeTests>.PlatformScopeOwnedBy(NullLogger<PlatformAdministratorScopeTests>.Instance, RouteText, Guid.Empty).Code.ShouldBe("RESTENDPOINTS-11052");
    }
}
