using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The identity of a run that acts as a person (FDW-6137), made in one place for the executor that runs it and for what judges its start
/// (FDW-8482). A run that acts as no person acts as a <see cref="TenantRunAuthenticationContext"/>.
/// </summary>
public static class PipelineRunContexts
{
    private const string AuthenticationType = "PipelineRunPerson";

    /// <summary>Makes the context of a run that acts as a person, narrowed to the run's roles.</summary>
    /// <param name="personId">The person the run acts as.</param>
    /// <param name="tenantId">The run's tenant.</param>
    /// <param name="isGlobalTenant">Whether that tenant is the global tenant.</param>
    /// <param name="runRoles">The roles the run acts with.</param>
    /// <param name="permissions">The permissions those roles carry.</param>
    /// <returns>The context, carrying the person, the tenant, the run's roles and their permissions.</returns>
    public static IAuthenticationContext OfPerson(
        Guid personId, Guid tenantId, bool isGlobalTenant, IReadOnlyList<string> runRoles, IReadOnlyCollection<string> permissions) =>
        new ClaimsPrincipalAuthenticationContext(
            new ClaimsPrincipal(new ClaimsIdentity(Claims(personId, tenantId, isGlobalTenant, runRoles, permissions), AuthenticationType)));

    // The claims an acting credential carries (ApiKeyAuthenticationHandler.ResolveActingAs): the person, the tenant, globalTenant for the global tenant,
    // each permission and each role, the role under both `roles` and the standard role claim. The roles are the run's, the permissions what they carry.
    // Why no audience (FDW-8366): it says which tenant a credential presented to a host serves, and a run presents none. A run acts in its process
    // with its roles' permissions. Without the claim, nothing that reaches a caller through its audience reaches a run.
    private static List<Claim> Claims(Guid personId, Guid tenantId, bool isGlobal, IReadOnlyList<string> runRoles, IReadOnlyCollection<string> permissions)
    {
        var claims = new List<Claim>
        {
            new(ClaimDefinitions.sub.Name, personId.ToString()),
            new(ClaimDefinitions.tenantId.Name, tenantId.ToString()),
        };
        if (isGlobal)
            claims.Add(new Claim(ClaimDefinitions.globalTenant.Name, "true"));

        claims.AddRange(permissions.Select(permission => new Claim(ClaimDefinitions.perm.Name, permission)));
        claims.AddRange(runRoles.Select(role => new Claim(ClaimDefinitions.roles.Name, role)));
        claims.AddRange(runRoles.Select(role => new Claim(ClaimTypes.Role, role)));
        return claims;
    }
}
