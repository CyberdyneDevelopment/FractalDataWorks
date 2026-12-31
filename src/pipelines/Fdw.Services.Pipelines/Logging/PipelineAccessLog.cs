using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Logging;

/// <summary>Messages about the right to manage pipelines and their owners.</summary>
/// <typeparam name="T">The logging class.</typeparam>
[MessageLoggingTypeCode("PIPELINEACCESS")]
public static partial class PipelineAccessLog<T>
{
    /// <summary>The owners of a pipeline, before the right is judged.</summary>
    [MessageLogging(EventId = 11950, Level = LogLevel.Trace, Message = "Judging the right to change pipeline '{name}': {count} owning workspace(s)")]
    public static partial IGenericMessage Judging(ILogger<T> logger, string name, int count);

    /// <summary>Why an owning workspace refuses the caller.</summary>
    [MessageLogging(EventId = 11951, Level = LogLevel.Debug, Message = "Workspace {workspaceId} refuses the change of pipeline '{name}': {reason}")]
    public static partial IGenericMessage OwnerRefuses(ILogger<T> logger, string name, Guid workspaceId, string reason);

    /// <summary>The caller may not manage pipelines in an owning workspace.</summary>
    [MessageLogging(EventId = 100001, Level = LogLevel.Warning,
        Message = "Pipeline '{name}' is not changed: the caller may not manage pipelines in workspace {workspaceId}",
        ClientMessage = "You may not change pipeline '{name}': that takes the right to manage pipelines in every workspace that owns it. Ask a manager of the owning workspace.")]
    public static partial IGenericMessage ChangeNotPermitted(ILogger<T> logger, string name, Guid workspaceId);

    /// <summary>The caller may not add pipelines to the workspace.</summary>
    [MessageLogging(EventId = 100002, Level = LogLevel.Warning,
        Message = "Pipeline '{name}' is not made: the caller may not add pipelines to the default workspace",
        ClientMessage = "You may not add pipeline '{name}' to the default workspace. Choose a workspace you may add pipelines to, or ask a manager of the default workspace.")]
    public static partial IGenericMessage CreateNotPermitted(ILogger<T> logger, string name);

    /// <summary>No live workspace owns the pipeline.</summary>
    [MessageLogging(EventId = 100003, Level = LogLevel.Warning,
        Message = "Pipeline '{name}' is not changed: no workspace owns it",
        ClientMessage = "Pipeline '{name}' has no owning workspace, so it cannot be changed. Somebody who holds 'workspaces:write' can give it one.")]
    public static partial IGenericMessage HasNoOwner(ILogger<T> logger, string name);

    /// <summary>The caller acts in no tenant.</summary>
    [MessageLogging(EventId = 100004, Level = LogLevel.Warning,
        Message = "Pipeline '{name}' is not changed: the caller acts in no tenant",
        ClientMessage = "You may change pipeline '{name}' only while you act in a tenant.")]
    public static partial IGenericMessage NoTenant(ILogger<T> logger, string name);

    /// <summary>The host does not register what the right is judged by.</summary>
    [MessageLogging(EventId = 61950, Level = LogLevel.Error,
        Message = "The right to change pipeline '{name}' cannot be judged: this host does not register the workspaces services",
        ClientMessage = "This server cannot tell who may change '{name}', so it is not changed. Tell an administrator.")]
    public static partial IGenericMessage RightUnavailable(ILogger<T> logger, string name);

    /// <summary>A pipeline that is not interactive is not detached from its workspace.</summary>
    [MessageLogging(EventId = 20950, Level = LogLevel.Warning,
        Message = "Pipeline '{name}' stays in workspace '{workspaceName}': it is not interactive and always has an owner",
        ClientMessage = "Pipeline '{name}' must have an owning workspace. Move it: attach it to another workspace as owned.")]
    public static partial IGenericMessage MustKeepOwner(ILogger<T> logger, string name, string workspaceName);

    /// <summary>A workspace that owns such pipelines is not deleted.</summary>
    [MessageLogging(EventId = 20951, Level = LogLevel.Warning,
        Message = "Workspace '{workspaceName}' is not deleted: it owns {pipelines}",
        ClientMessage = "Workspace '{workspaceName}' still owns these pipelines: {pipelines}. Move them to another workspace or delete them first.")]
    public static partial IGenericMessage WorkspaceOwnsPipelines(ILogger<T> logger, string workspaceName, string pipelines);

    /// <summary>A failure rule's switching off reached a pipeline it cannot write.</summary>
    [MessageLogging(EventId = 20952, Level = LogLevel.Error,
        Message = "Pipeline '{name}' is not switched off: its implementation records no failure rule",
        ClientMessage = "Pipeline '{name}' cannot be switched off by a failure rule.")]
    public static partial IGenericMessage NotDisabledByARule(ILogger<T> logger, string name);
}
