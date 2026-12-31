using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// MessageLogging for the evaluation endpoints (FDW-3948): creating, replacing and deleting an evaluation, and attaching and detaching it.
/// EventId range: 11006–11013 (band 1, all log lines); 101009, a 403, since FDW-9867.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("EVALUATIONS")]
public static partial class EvaluationEndpointLog<T>
{
    /// <summary>Logs an evaluation being created.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information, Message = "Creating {type} evaluation '{name}' with {rules} rule(s)")]
    public static partial IGenericMessage Creating(ILogger<T> logger, string type, string name, int rules);

    /// <summary>Logs an evaluation being replaced.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information, Message = "Replacing evaluation '{name}' with {rules} rule(s)")]
    public static partial IGenericMessage Replacing(ILogger<T> logger, string name, int rules);

    /// <summary>Logs an evaluation being deleted.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information, Message = "Deleting evaluation '{name}'")]
    public static partial IGenericMessage Deleting(ILogger<T> logger, string name);

    /// <summary>Logs an evaluation that was saved and cannot be read back.</summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Error, Message = "Evaluation '{name}' was saved and cannot be read back")]
    public static partial IGenericMessage SavedButUnreadable(ILogger<T> logger, string name);

    /// <summary>Logs an evaluation being attached to a subject.</summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Information, Message = "Attaching evaluation '{name}' to {kind} '{subject}'")]
    public static partial IGenericMessage Attaching(ILogger<T> logger, string name, string kind, string subject);

    /// <summary>Logs the evaluations of a subject being read.</summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Debug, Message = "Reading the evaluations attached to {kind} '{subject}'")]
    public static partial IGenericMessage ReadingSubject(ILogger<T> logger, string kind, string subject);

    /// <summary>Logs an evaluation being detached from a subject.</summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Information, Message = "Detaching evaluation '{name}' from {kind} '{subject}'")]
    public static partial IGenericMessage Detaching(ILogger<T> logger, string name, string kind, string subject);

    /// <summary>Logs an evaluation being turned on or off (FDW-9546).</summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Information, Message = "Setting evaluation '{name}' enabled to {isEnabled}")]
    public static partial IGenericMessage SettingEnabled(ILogger<T> logger, string name, bool isEnabled);

    /// <summary>A call on an evaluation whose type states a permission the caller does not hold (FDW-9867).</summary>
    [MessageLogging(EventId = 101009, Level = LogLevel.Warning,
        Message = "Permission denied for userId='{userId}' (reference '{referenceId}'): the evaluation type '{type}' requires the permission '{requiredPermission}'",
        ClientMessage = "This needs the permission '{requiredPermission}', which you do not hold.")]
    public static partial IGenericMessage PermissionRequired(ILogger<T> logger, string userId, string referenceId, string type, string requiredPermission);
}
