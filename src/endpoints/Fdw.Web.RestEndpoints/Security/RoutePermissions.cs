using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.AspNetCore.Http;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The permissions a route asks for, read from its declared policy (FDW-9788): the one reader the permission check and the target check share, so the
/// two never disagree about what a route requires.
/// </summary>
internal static class RoutePermissions
{
    /// <summary>Gets the permissions the route of a request asks for, any one of which is enough, each as <c>{resource}:{action}</c>.</summary>
    /// <param name="httpContext">The request's context.</param>
    /// <returns>The permissions, or none when the route declares no permission policy, or declares one that is no permission.</returns>
    public static IReadOnlyList<string> Of(HttpContext httpContext)
    {
        if (PolicyName(httpContext) is not { Length: > 0 } policyName || !TryParse(policyName, out var permissions))
        {
            return [];
        }

        return [.. permissions.Select(p => $"{p.Resource}:{p.Action}")];
    }

    private static string? PolicyName(HttpContext httpContext)
    {
        var endpoint = httpContext.GetEndpoint();
        if (endpoint is null)
            return null;

        var authorizeData = endpoint.Metadata
            .OfType<Microsoft.AspNetCore.Authorization.IAuthorizeData>()
            .FirstOrDefault();

        return authorizeData?.Policy;
    }

    private static bool TryParse(string policyName, out IReadOnlyList<(string Resource, string Action)> permissions)
    {
        permissions = [];

        if (policyName.StartsWith("epPolicy:", StringComparison.OrdinalIgnoreCase))
            return false;

        // The platform-admin policy is shaped like a permission but is not one: no token carries it as a perm
        // claim, so treating it as one would refuse every caller. The policy provider answers it from the
        // Admin role and the global-tenant claim.
        if (string.Equals(policyName, AuthConstants.PlatformAdminPolicy, StringComparison.Ordinal))
            return false;

        return PermissionPolicyName.TryParse(policyName, out permissions);
    }
}
