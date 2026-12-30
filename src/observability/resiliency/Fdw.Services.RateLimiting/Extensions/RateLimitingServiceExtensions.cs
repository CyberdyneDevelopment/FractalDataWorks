using System;
using System.Threading.RateLimiting;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Fdw.Services.RateLimiting.Abstractions;
using Fdw.Services.RateLimiting.Handlers;
using Fdw.Services.RateLimiting.Logging;
using Fdw.Services.Settings;

namespace Fdw.Services.RateLimiting.Extensions;

/// <summary>
/// Extension methods for registering rate limiting services with dependency injection.
/// </summary>
/// <remarks>
/// <para>
/// These extensions integrate Fdw rate limit policies from the
/// <see cref="RateLimitPolicies"/> TypeCollection with ASP.NET Core's built-in
/// rate limiting middleware.
/// </para>
/// <para>
/// All policies defined in the TypeCollection are automatically registered as
/// named rate limiters that can be applied via attributes or middleware configuration.
/// </para>
/// </remarks>
public static class RateLimitingServiceExtensions
{
    /// <summary>
    /// Adds rate limiting services using FDW RateLimitPolicies TypeCollection.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configure">Optional action to further configure rate limiter options.</param>
    /// <returns>The service collection for chaining.</returns>
    /// <remarks>
    /// <para>
    /// This method:
    /// </para>
    /// <list type="number">
    /// <item>Iterates all policies from <see cref="RateLimitPolicies.All()"/></item>
    /// <item>Registers each policy as a named rate limiter whose allowance is read from its settings for each request</item>
    /// <item>Sets the rejection handler to <see cref="RateLimitRejectionHandler.HandleRejection"/></item>
    /// <item>Applies any additional configuration from the <paramref name="configure"/> action</item>
    /// </list>
    /// <para>
    /// The host must also register the platform's settings (<see cref="IEffectiveSettingsProvider"/>) and have each policy's
    /// <c>RateLimit.{policy}.*</c> settings in its baseline runtime script: a request under a policy whose setting is absent
    /// is refused with a 500 that names the setting, never given a made-up allowance (FDW-1945).
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // In Program.cs or Startup.cs
    /// builder.Services.AddFrameworkRateLimiting();
    ///
    /// // Or with additional configuration
    /// builder.Services.AddFrameworkRateLimiting(options =>
    /// {
    ///     options.RejectionStatusCode = 429;
    /// });
    ///
    /// // Later in the pipeline
    /// app.UseFrameworkRateLimiter();
    ///
    /// // Apply to endpoints
    /// app.MapGet("/api/data", () => "Hello")
    ///    .RequireRateLimiting("Standard");
    /// </code>
    /// </example>
    public static IServiceCollection AddFrameworkRateLimiting(
        this IServiceCollection services,
        Action<RateLimiterOptions>? configure = null)
    {
        services.AddRateLimiter(options =>
        {
            // Register all policies from TypeCollection
            var policies = RateLimitPolicies.All();
            foreach (var policy in policies)
            {
                RegisterPolicy(options, policy);
            }

            // Apply any additional configuration
            configure?.Invoke(options);

            // Set rejection handler to return 429 with Retry-After
            options.OnRejected = RateLimitRejectionHandler.HandleRejection;
        });

        return services;
    }

    /// <summary>
    /// Adds rate limiting services with logging support.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="loggerFactory">The logger factory for logging policy registration.</param>
    /// <param name="configure">Optional action to further configure rate limiter options.</param>
    /// <returns>The service collection for chaining.</returns>
    /// <remarks>
    /// <para>
    /// This overload provides logging during policy registration using the provided logger factory.
    /// Use this when you want to see policy registration logs during startup.
    /// </para>
    /// </remarks>
    public static IServiceCollection AddFrameworkRateLimiting(
        this IServiceCollection services,
        ILoggerFactory loggerFactory,
        Action<RateLimiterOptions>? configure = null)
    {
        var logger = loggerFactory?.CreateLogger(typeof(RateLimitingServiceExtensions)).ForOwner<RateLimitPolicyBase>();

        services.AddRateLimiter(options =>
        {
            // Register all policies from TypeCollection
            var policies = RateLimitPolicies.All();
            foreach (var policy in policies)
            {
                RegisterPolicy(options, policy);

                if (logger != null)
                {
                    RateLimitLog<RateLimitPolicyBase>.PolicyRegistered(logger, policy.Name);
                }
            }

            if (logger != null)
            {
                RateLimitLog<RateLimitPolicyBase>.AllPoliciesRegistered(logger, policies.Count);
            }

            // Apply any additional configuration
            configure?.Invoke(options);

            // Set rejection handler to return 429 with Retry-After
            options.OnRejected = RateLimitRejectionHandler.HandleRejection;
        });

        return services;
    }

    /// <summary>
    /// Places the rate limiter in the pipeline, with the step that reads each request's allowance from the settings just before it.
    /// Use it in place of <c>UseRateLimiter</c>, after authentication and after the caller's company is known.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseFrameworkRateLimiter(this IApplicationBuilder app)
    {
        app.UseMiddleware<RateLimitAllowanceMiddleware>();
        return app.UseRateLimiter();
    }

    /// <summary>
    /// Registers a single rate limit policy with the rate limiter options.
    /// </summary>
    /// <param name="options">The rate limiter options to register the policy with.</param>
    /// <param name="policy">The rate limit policy to register.</param>
    /// <remarks>
    /// The policy is registered by its name only. Which algorithm counts its requests, and with what numbers, is not known
    /// until a request arrives: <see cref="PartitionFor"/> reads it from the policy's settings and the algorithm builds its own
    /// limiter, so there is no switch on the algorithm here.
    /// </remarks>
    private static void RegisterPolicy(RateLimiterOptions options, IRateLimitPolicy policy)
    {
        options.AddPolicy(policy.Name, httpContext => PartitionFor(policy, httpContext));
    }

    /// <summary>
    /// Gets the bucket a request counts against under a policy: the one its partitioning names for the request, each with
    /// the allowance the policy's settings give for the request.
    /// </summary>
    /// <param name="policy">The policy the request is counted under.</param>
    /// <param name="httpContext">The request.</param>
    /// <returns>The request's bucket.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the allowance was not read for the request (the pipeline lacks <see cref="UseFrameworkRateLimiter"/>), or when the request has no identity the policy's partitioning needs. It is
    /// never given a made-up allowance or a bucket everyone shares: the limiter runs after authentication, so either is a fault
    /// to find, not a case to absorb.
    /// </exception>
    /// <exception cref="UnsuccessfulResultException">
    /// The policy's allowance cannot be read from its settings: a setting that is not set, or a value the limiter cannot use.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The allowance is read for each request (FDW-1945), awaited just before the limiter runs (<see cref="UseFrameworkRateLimiter"/>), for the company the caller is acting in (FDW-1946), so a setting an
    /// operator changes holds from the next request, and a company's own value for it holds for its callers. The bucket's key
    /// begins with the allowance's fingerprint, so a changed setting starts a new bucket under the new numbers and the old one
    /// is left to age out; a limiter is never edited in place. Two companies held to different numbers never share a bucket for
    /// that reason; two held to the same numbers share exactly as much as the policy's way of counting says (a shared bucket is
    /// still one, each caller's and each address's is still their own).
    /// </para>
    /// <para>
    /// Before TC-380 every policy used its own name as the key, so all callers shared one bucket per policy and one busy
    /// caller, or a restart that made every client retry at once, refused all the others.
    /// </para>
    /// </remarks>
    public static RateLimitPartition<string> PartitionFor(IRateLimitPolicy policy, HttpContext httpContext)
    {
        var allowance = RateLimitAllowanceMiddleware.Of(httpContext, policy);
        if (!allowance.HasSucceeded(out var allowanceValue))
        {
            throw new UnsuccessfulResultException(allowance.WithoutValue());
        }

        var held = allowanceValue!;
        return RateLimitPartition.Get(
            held.Fingerprint + "|" + held.Partitioning.KeyOf(policy, httpContext.User, httpContext.Connection.RemoteIpAddress),
            _ => held.Algorithm.CreateLimiter(held));
    }
}
