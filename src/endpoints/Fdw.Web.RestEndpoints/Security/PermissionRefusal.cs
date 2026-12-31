using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Fdw.Claims.Abstractions;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// Builds the answer to a call refused for a missing permission, in one place for every place that refuses one (FDW-2271): the declared message is logged with the
/// request's reference, and the problem body the caller gets carries the same reference and names the permission needed.
/// </summary>
internal static class PermissionRefusal
{
    /// <summary>Logs the refusal and returns the status and problem body to send.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="httpContext">The refused request.</param>
    /// <param name="logger">The logger of the refusing component.</param>
    /// <param name="requiredPermission">The permission, or the policy name, the endpoint states.</param>
    internal static (int StatusCode, ProblemDetails Problem) Of<TOwner>(HttpContext httpContext, ILogger<TOwner> logger, string requiredPermission) =>
        ResultHttpStatusMapper.Map(
            Failure.From(EndpointLogger<TOwner>.PermissionDeniedByPreProcessor(
                logger,
                CallerClaims.UserId(httpContext.User) ?? string.Empty,
                requiredPermission,
                httpContext.TraceIdentifier)),
            httpContext);
}
