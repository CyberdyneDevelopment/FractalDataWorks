using System;
using System.Collections.Generic;
using Fdw.Operations.Execution;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Settings;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>The tenant check of the run services, over the framework's own rule for a caller's tenants.</summary>
internal static class RunReach
{
    /// <summary>The check for the host's own work.</summary>
    public static RunTenantReach System() => Of(new SystemAuthenticationContext());

    /// <summary>The check for a person who acts in a tenant.</summary>
    public static RunTenantReach Person(Guid tenant)
    {
        var person = new Mock<IAuthenticationContext>();
        person.SetupGet(c => c.IsAuthenticated).Returns(true);
        person.SetupGet(c => c.ActiveTenantId).Returns(tenant);
        person.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>(StringComparer.Ordinal));
        return Of(person.Object);
    }

    /// <summary>The check for a caller, or for none.</summary>
    public static RunTenantReach Of(IAuthenticationContext? caller)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller);
        return Of(accessor.Object);
    }

    /// <summary>The check for the caller an accessor holds.</summary>
    public static RunTenantReach Of(IAuthenticationContextAccessor accessor) =>
        new(new ExecutionTenantScopes(new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict).Object, accessor, new Dictionary<string, object>(StringComparer.Ordinal), memberships: null), accessor);
}
