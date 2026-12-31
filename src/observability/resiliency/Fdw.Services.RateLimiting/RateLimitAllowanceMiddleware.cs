using System;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.RateLimiting.Extensions;
using Fdw.Services.RateLimiting.Abstractions;
using Fdw.Services.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.RateLimiting;

/// <summary>
/// Reads the allowance of the rate limit policy a request is held to, before the rate limiter runs, and carries it on the request.
/// </summary>
/// <remarks>
/// Why a step of its own: the rate limiter asks for a request's bucket synchronously, and a setting is read awaited (FDW-9091).
/// This runs just before <c>UseRateLimiter</c>, after the endpoint is chosen and the caller identified, reads the allowance of the policy the
/// endpoint names (for the company the caller acts in, FDW-1946), and <see cref="RateLimitingServiceExtensions.PartitionFor"/> takes it from the
/// request. An endpoint that names no policy of this collection is left to the limiter as it was.
/// </remarks>
public sealed class RateLimitAllowanceMiddleware
{
    private const string ItemPrefix = "Fdw.RateLimiting.Allowance|";

    private readonly RequestDelegate _next;

    /// <summary>Initializes a new instance of the <see cref="RateLimitAllowanceMiddleware"/> class.</summary>
    /// <param name="next">The next step of the pipeline.</param>
    public RateLimitAllowanceMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>Finds the allowance a request was read for, under a policy.</summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="policy">The policy the request is counted under.</param>
    /// <returns>The allowance, or the refusal that stopped it being read.</returns>
    /// <exception cref="InvalidOperationException">The step that reads it did not run for this request.</exception>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Result<RateLimitAllowance> Of(HttpContext httpContext, IRateLimitPolicy policy)
        => httpContext.Items.TryGetValue(ItemPrefix + policy.Name, out var read) && read is Result<RateLimitAllowance> allowance
            ? allowance
            : throw new InvalidOperationException(
                $"The allowance of rate limit policy '{policy.Name}' was not read for this request: the pipeline must call UseFrameworkRateLimiter, which reads it just before the rate limiter runs.");

    /// <summary>Reads the allowance of the policy the request's endpoint names, and carries it on the request.</summary>
    /// <param name="httpContext">The request.</param>
    /// <returns>A task that completes when the rest of the pipeline has.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the request's company claim is not a company id.</exception>
    public async Task Invoke(HttpContext httpContext)
    {
        var endpoint = httpContext.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<DisableRateLimitingAttribute>() is null
            && endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName is { } name
            && RateLimitPolicies.ByName(name) is var policy
            && !ReferenceEquals(policy, RateLimitPolicies.NotFound))
        {
            httpContext.Items[ItemPrefix + policy.Name] = await RateLimitAllowances.Read(
                httpContext.RequestServices.GetRequiredService<IEffectiveSettingsProvider>(),
                policy,
                RateLimitCompany.Of(httpContext.User),
                httpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger<RateLimitAllowanceMiddleware>(),
                httpContext.RequestAborted).ConfigureAwait(false);
        }

        await _next(httpContext).ConfigureAwait(false);
    }
}
