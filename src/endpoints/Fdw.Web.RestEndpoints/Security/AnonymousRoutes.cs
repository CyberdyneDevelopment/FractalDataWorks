using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// Whether the route of a request admits anonymous calls for the verb being served (FDW-9803), read from the routed endpoint's metadata.
/// </summary>
/// <remarks>
/// FastEndpoints maps each verb of an endpoint as its own route and marks with <see cref="IAllowAnonymous"/> the route of each verb its
/// <c>EndpointDefinition.AnonymousVerbs</c> holds (<c>AllowAnonymous()</c> holds every verb, <c>AllowAnonymous(Http.GET)</c> one). That mark is what
/// the ASP.NET authorization middleware reads to let a call with no credential reach the endpoint, so a check reading it judges the same route the
/// middleware let in. No list of routes is kept anywhere.
/// </remarks>
internal static class AnonymousRoutes
{
    /// <summary>Gets whether the route of a request admits anonymous calls for the verb being served.</summary>
    /// <param name="httpContext">The request's context.</param>
    /// <returns>True when the routed endpoint carries <see cref="IAllowAnonymous"/>; false when it does not, or when no endpoint is routed.</returns>
    public static bool Admits(HttpContext httpContext)
        => httpContext.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null;
}
