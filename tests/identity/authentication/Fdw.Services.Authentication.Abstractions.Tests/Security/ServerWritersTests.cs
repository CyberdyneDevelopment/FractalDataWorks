using System;
using System.Collections.Generic;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Authentication.Abstractions.Tests.Security;

/// <summary>FDW-8232: who may write a row in force for the whole server: a caller acting in the global tenant, or a system context for no tenant.</summary>
public sealed class ServerWritersTests
{
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security.FDW8232")]
    [InlineData(true, false, false, true)]    // a token for the global tenant
    [InlineData(false, false, true, false)]   // a token for a named tenant
    [InlineData(false, true, false, true)]    // a system context for no tenant (host start, platform lookups)
    [InlineData(false, true, true, false)]    // a system context working for a named tenant: what it writes would belong to that tenant
    [InlineData(true, true, true, false)]     // a system context never reads a person's claim, even one stated beside it
    public void OnlyTheGlobalTenantOrASystemContextForNoTenantMayWriteForTheServer(bool globalTenantClaim, bool system, bool forATenant, bool may)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal);
        if (globalTenantClaim)
            claims["globalTenant"] = "true";

        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.Claims).Returns(claims);
        caller.SetupGet(c => c.IsSystemContext).Returns(system);
        caller.SetupGet(c => c.ActiveTenantId).Returns(forATenant ? Guid.CreateVersion7() : null);

        ServerWriters.May(caller.Object).ShouldBe(may);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security.FDW8232")]
    public void NoCallerMayNotWriteForTheServer() => ServerWriters.May(null).ShouldBeFalse();
}
