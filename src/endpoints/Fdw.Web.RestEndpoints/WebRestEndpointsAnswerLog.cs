using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints;

/// <summary>The coded messages the webrestendpoints endpoints answer a refusal or a fault with: one per reason, each with the client text it shows (FDW-2335).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WEBRESTANSWERS")]
public static partial class WebRestEndpointsAnswerLog<T>
{

    /// <summary>Logs that The request to generic was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 50001, Level = LogLevel.Warning, Message = "The request to generic was refused: the caller is not signed in", ClientMessage = "You must be signed in to generic")]
    public static partial IGenericMessage GenericNotSignedIn(ILogger<T> logger);

    /// <summary>Logs why the authorization check of a request failed. The caller is not told.</summary>
    [MessageLogging(EventId = 50002, Level = LogLevel.Warning, Message = "The authorization check of the request failed: {reason}")]
    public static partial IGenericMessage AuthorizationCheckFailed(ILogger<T> logger, string reason);

    /// <summary>Logs that a triggered execution was created but did not move to the Triggered state.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error,
        Message = "The execution '{executionId}' of {resourceName} '{name}' was created but not moved to the Triggered state: {reason}",
        ClientMessage = "The execution '{executionId}' was created but not moved to the Triggered state.")]
    public static partial IGenericMessage ExecutionNotTriggered(ILogger<T> logger, Guid executionId, string resourceName, string name, string reason);

    /// <summary>Logs that a triggered execution was created but not dispatched.</summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Error,
        Message = "The execution '{executionId}' of {resourceName} '{name}' was created but not dispatched: {reason}",
        ClientMessage = "The execution '{executionId}' was created but not dispatched.")]
    public static partial IGenericMessage ExecutionNotDispatched(ILogger<T> logger, Guid executionId, string resourceName, string name, string reason);

    /// <summary>Logs that a triggered execution was created and its move to the Triggered state was cancelled.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Warning,
        Message = "The execution '{executionId}' of {resourceName} '{name}' was created but not moved to the Triggered state: the step was cancelled",
        ClientMessage = "The execution '{executionId}' was created but not moved to the Triggered state, because the step was cancelled.")]
    public static partial IGenericMessage ExecutionTriggerCancelled(ILogger<T> logger, Guid executionId, string resourceName, string name);

    /// <summary>Logs that a triggered execution was created and its dispatch was cancelled.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Warning,
        Message = "The execution '{executionId}' of {resourceName} '{name}' was created but not dispatched: the step was cancelled",
        ClientMessage = "The execution '{executionId}' was created but not dispatched, because the step was cancelled.")]
    public static partial IGenericMessage ExecutionDispatchCancelled(ILogger<T> logger, Guid executionId, string resourceName, string name);
}
