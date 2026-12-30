using System;
using System.Collections.Generic;
using System.Security.Claims;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.EtlGateway;

namespace Fdw.Services.Etl.Tests.Gateway;

/// <summary>Tests for who may maintain a data store the host declares (FDW-10466).</summary>
public sealed class HostStoreMaintenanceTests
{
    private static readonly Guid Tenant = new("11111111-1111-1111-1111-111111111111");

    private static ClaimsPrincipalAuthenticationContext Person(Guid tenant, string? globalTenant)
    {
        List<Claim> claims = [new("sub", Guid.CreateVersion7().ToString()), new("tenantId", tenant.ToString()), new("roles", "DataEngineer")];
        if (globalTenant is not null)
        {
            claims.Add(new Claim("globalTenant", globalTenant));
        }

        return new ClaimsPrincipalAuthenticationContext(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")));
    }

    private static TenantRunAuthenticationContext Run(Guid tenant) => new(Guid.CreateVersion7(), "Tidy", tenant, ["DataEngineer"], []);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void APersonAndARunOfTheGlobalTenantMay()
    {
        HostStoreMaintenance.May(Person(AuthConstants.GlobalTenantId, "true")).ShouldBeTrue();
        HostStoreMaintenance.May(Run(AuthConstants.GlobalTenantId)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void APersonAndARunOfAnyOtherTenantMayNot()
    {
        HostStoreMaintenance.May(Person(Tenant, null)).ShouldBeFalse();
        HostStoreMaintenance.May(Person(Tenant, "false")).ShouldBeFalse();
        HostStoreMaintenance.May(Run(Tenant)).ShouldBeFalse();
        HostStoreMaintenance.May(Run(AuthConstants.SystemTenantId)).ShouldBeFalse();
        HostStoreMaintenance.May(null).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ASystemContextMayOnlyWhenItWorksForNoTenant(bool hasTenant, bool may)
    {
        var system = new Mock<IAuthenticationContext>();
        system.SetupGet(c => c.IsSystemContext).Returns(true);
        system.SetupGet(c => c.ActiveTenantId).Returns(hasTenant ? Tenant : null);

        HostStoreMaintenance.May(system.Object).ShouldBe(may);
    }
}
