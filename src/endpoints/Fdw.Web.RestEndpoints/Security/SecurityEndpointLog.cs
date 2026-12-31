using System;
using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// MessageLogging for security-tier endpoint configuration and observability.
/// EventId range: 6400-6420
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RESTENDPOINTS")]
public static partial class SecurityEndpointLog<T>
{
    /// <summary>
    /// Logs when a security-tier endpoint is configured during startup.
    /// </summary>
    [MessageLogging(
        EventId = 11015,
        Level = LogLevel.Trace,
        Message = "Endpoint '{endpointName}' configured with security tier '{securityTier}' at route '{route}'")]
    public static partial IGenericMessage EndpointConfigured(
        ILogger<T> logger,
        string endpointName,
        string securityTier,
        string route);

    /// <summary>
    /// Logs when a rate limit policy is applied to an endpoint.
    /// </summary>
    [MessageLogging(
        EventId = 11016,
        Level = LogLevel.Debug,
        Message = "Rate limit policy '{policyName}' applied to endpoint '{endpointName}'")]
    public static partial IGenericMessage RateLimitPolicyApplied(
        ILogger<T> logger,
        string endpointName,
        string policyName);

    /// <summary>
    /// Logs when an authorization policy is applied to an endpoint.
    /// </summary>
    [MessageLogging(
        EventId = 11017,
        Level = LogLevel.Debug,
        Message = "Authorization policy '{policyName}' applied to endpoint '{endpointName}'")]
    public static partial IGenericMessage AuthorizationPolicyApplied(
        ILogger<T> logger,
        string endpointName,
        string policyName);

    /// <summary>
    /// Logs when an endpoint is configured for anonymous access.
    /// </summary>
    [MessageLogging(
        EventId = 11018,
        Level = LogLevel.Information,
        Message = "Anonymous access configured for endpoint '{endpointName}' at route '{route}'")]
    public static partial IGenericMessage AnonymousAccessConfigured(
        ILogger<T> logger,
        string endpointName,
        string route);

    /// <summary>
    /// Logs when development mode bypasses authentication/authorization for an endpoint.
    /// </summary>
    [MessageLogging(
        EventId = 11019,
        Level = LogLevel.Warning,
        Message = "Development mode bypass active for endpoint '{endpointName}'")]
    public static partial IGenericMessage DevelopmentModeBypassActive(
        ILogger<T> logger,
        string endpointName);

    /// <summary>
    /// Logs that a route reads and writes in the platform's scope because its caller is a platform administrator (FDW-9246).
    /// </summary>
    [MessageLogging(
        EventId = 11050,
        Level = LogLevel.Trace,
        Message = "Route '{route}' reads and writes in the platform's scope: the caller is a platform administrator, who reads the platform's own rows")]
    public static partial IGenericMessage PlatformScopeEntered(
        ILogger<T> logger,
        string route);

    /// <summary>
    /// Logs that a route reads and writes in the caller's own session because the caller is not a platform administrator (FDW-9246).
    /// </summary>
    [MessageLogging(
        EventId = 11051,
        Level = LogLevel.Trace,
        Message = "Route '{route}' reads and writes in the caller's own session: the caller is not a platform administrator, so the tenant row policy decides what it reads")]
    public static partial IGenericMessage CallerScopeKept(
        ILogger<T> logger,
        string route);

    /// <summary>
    /// Logs that a platform administrator's write runs in the platform's scope for the tenant that owns the changed row (FDW-9246).
    /// </summary>
    [MessageLogging(
        EventId = 11052,
        Level = LogLevel.Trace,
        Message = "Route '{route}' writes in the platform's scope for tenant '{owner}': the changed row belongs to it, so the rows written stay its own")]
    public static partial IGenericMessage PlatformScopeOwnedBy(
        ILogger<T> logger,
        string route,
        Guid owner);
}
