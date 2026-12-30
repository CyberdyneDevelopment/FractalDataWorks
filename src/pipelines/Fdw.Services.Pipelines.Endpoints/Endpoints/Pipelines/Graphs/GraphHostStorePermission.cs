using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Makes the check of who may save a graph that maintains a data store the host declares (FDW-10466).</summary>
public static class GraphHostStorePermission
{
    /// <summary>Makes the check for the caller of a request.</summary>
    /// <param name="context">The request being served.</param>
    /// <returns>The check.</returns>
    public static GraphHostStoreAccess For(HttpContext context) =>
        new(context.RequestServices.GetRequiredService<IDataStoreProvider>(), new ClaimsPrincipalAuthenticationContext(context.User));
}
