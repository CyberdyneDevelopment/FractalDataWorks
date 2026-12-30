using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization.Logging;

/// <summary>
/// MessageLogging for the scope check.
/// EventId ranges: 12780-12781 (allowed), 22780 (no scope named, 400), 52780 (not signed in, 401), 102780-102782 (signed in but not allowed, 403).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHORIZATION")]
public static partial class ScopeAuthorityLog<T>
{
    /// <summary>Logs that a caller was allowed to act at a scope.</summary>
    [MessageLogging(EventId = 12780, Level = LogLevel.Information, Message = "Allowed: the caller holds '{right}' at {scope} or above")]
    public static partial IGenericMessage Allowed(ILogger<T> logger, string right, string scope);

    /// <summary>Logs that a platform administrator was allowed to act at a scope without holding a role there (FDW-2852).</summary>
    [MessageLogging(EventId = 12781, Level = LogLevel.Information, Message = "Allowed: the caller administers the platform, so '{right}' holds at {scope}")]
    public static partial IGenericMessage AllowedPlatformAdministrator(ILogger<T> logger, string right, string scope);

    /// <summary>Logs that a check was refused because the thing named no tenant.</summary>
    [MessageLogging(EventId = 22780, Level = LogLevel.Warning, Message = "Refused '{right}': the thing names no tenant, so there is no scope to judge it at")]
    public static partial IGenericMessage NoScope(ILogger<T> logger, string right);

    /// <summary>Logs that a check was refused because nobody is signed in.</summary>
    [MessageLogging(EventId = 52780, Level = LogLevel.Warning, Message = "Refused '{right}' at {scope}: the caller is not signed in")]
    public static partial IGenericMessage CallerRequired(ILogger<T> logger, string right, string scope);

    /// <summary>Logs that a check was refused because the thing is in a tenant the caller does not act in.</summary>
    [MessageLogging(EventId = 102780, Level = LogLevel.Warning, Message = "Refused '{right}' at {scope}: the caller does not act in that tenant")]
    public static partial IGenericMessage OtherTenant(ILogger<T> logger, string right, string scope);

    /// <summary>Logs that a check was refused because the caller's session does not hold the right.</summary>
    [MessageLogging(EventId = 102781, Level = LogLevel.Warning, Message = "Refused '{right}' at {scope}: the caller's session does not hold it")]
    public static partial IGenericMessage SessionLacksRight(ILogger<T> logger, string right, string scope);

    /// <summary>Logs that a check was refused because the caller holds the right at no scope that reaches the thing.</summary>
    [MessageLogging(EventId = 102782, Level = LogLevel.Warning, Message = "Refused '{right}' at {scope}: the caller holds it at no scope that reaches the thing")]
    public static partial IGenericMessage RightNotHeldAtScope(ILogger<T> logger, string right, string scope);

    /// <summary>Error: checking a right on a scope needs the right; an empty right is refused.</summary>
    [MessageLogging(EventId = 21800, Level = LogLevel.Error,
        Message = "Checking a right on a scope needs the right, and the right given is empty")]
    public static partial IGenericMessage ScopeRightRequired(ILogger<T> logger);
}
