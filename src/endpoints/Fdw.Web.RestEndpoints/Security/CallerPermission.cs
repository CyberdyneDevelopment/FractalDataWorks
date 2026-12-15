using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// Whether a call may do what a permission says, for a route that learns the permission it needs only from the row it acts on (FDW-9867). The route keeps its own
/// policy, which admits a caller that holds any one of the permissions it can need; the handler asks this for the one the row needs.
/// </summary>
public static class CallerPermission
{
    /// <summary>
    /// True when the route admits anonymous calls for the verb served, so there is no caller to hold to a permission, or when the authorization policy of that
    /// permission admits the caller: the same policy a route that states the permission is judged by.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="permission">The permission, as <c>resource:action</c>.</param>
    /// <returns>Whether the caller may.</returns>
    public static async Task<bool> Holds(HttpContext context, string permission) =>
        AnonymousRoutes.Admits(context)
        || (await context.RequestServices.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.User, null, permission).ConfigureAwait(false)).Succeeded;
}
