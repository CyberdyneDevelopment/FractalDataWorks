using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>
/// MessageLogging for the policy endpoints (FDW-9493): creating, replacing and deleting a policy, and releasing its holds.
/// EventId range: 11940-11947, 51940, 91940.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("POLICIES")]
public static partial class PolicyEndpointLog<T>
{
    /// <summary>Logs a policy being created.</summary>
    [MessageLogging(EventId = 11940, Level = LogLevel.Information, Message = "Creating {type} policy '{name}'")]
    public static partial IGenericMessage Creating(ILogger<T> logger, string type, string name);

    /// <summary>Logs a policy being replaced.</summary>
    [MessageLogging(EventId = 11941, Level = LogLevel.Information, Message = "Replacing policy {policyId} ('{name}')")]
    public static partial IGenericMessage Replacing(ILogger<T> logger, Guid policyId, string name);

    /// <summary>Logs a policy being deleted.</summary>
    [MessageLogging(EventId = 11942, Level = LogLevel.Information, Message = "Deleting policy {policyId}")]
    public static partial IGenericMessage Deleting(ILogger<T> logger, Guid policyId);

    /// <summary>Logs the holds of a policy released by a person.</summary>
    [MessageLogging(EventId = 11943, Level = LogLevel.Information, Message = "{releasedBy} released {count} hold(s) of policy {policyId}")]
    public static partial IGenericMessage Released(ILogger<T> logger, Guid policyId, string releasedBy, int count);

    /// <summary>Logs the usages of a policy read.</summary>
    [MessageLogging(EventId = 11944, Level = LogLevel.Trace, Message = "Policy {policyId} is fired by {count} rule(s)")]
    public static partial IGenericMessage UsagesRead(ILogger<T> logger, Guid policyId, int count);

    /// <summary>Logs the open holds read.</summary>
    [MessageLogging(EventId = 11945, Level = LogLevel.Trace, Message = "{count} hold(s) are open")]
    public static partial IGenericMessage HoldsRead(ILogger<T> logger, int count);

    /// <summary>Logs a release asked by a caller who is not signed in.</summary>
    [MessageLogging(EventId = 51940, Level = LogLevel.Warning, Message = "The holds of policy {policyId} were not released: the caller is not signed in",
        ClientMessage = "Sign in to release a policy's holds")]
    public static partial IGenericMessage ReleaseNotSignedIn(ILogger<T> logger, Guid policyId);

    /// <summary>Logs a policy that was saved and cannot be read back.</summary>
    [MessageLogging(EventId = 91940, Level = LogLevel.Error, Message = "Policy '{name}' was saved and cannot be read back")]
    public static partial IGenericMessage SavedButUnreadable(ILogger<T> logger, string name);
}
