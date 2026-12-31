using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The coded messages the workspaces endpoints answer a refusal or a fault with: one per reason, each with the client text it shows (FDW-2335).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WSPACEANSWERS")]
public static partial class WorkspacesAnswerLog<T>
{

    /// <summary>Logs that Workspace member was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Workspace member was not found, or is not visible to the caller", ClientMessage = "Workspace member was not found")]
    public static partial IGenericMessage RemoveWorkspaceMemberWorkspacememberNotFound(ILogger<T> logger);

    /// <summary>Logs that Detach workspace resource was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30002, Level = LogLevel.Warning, Message = "Detach workspace resource was not found, or is not visible to the caller", ClientMessage = "Detach workspace resource was not found")]
    public static partial IGenericMessage DetachWorkspaceResourceDetachworkspaceresourceNotFound(ILogger<T> logger);

    /// <summary>Logs that Detach workspace relationship was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30003, Level = LogLevel.Warning, Message = "Detach workspace relationship was not found, or is not visible to the caller", ClientMessage = "Detach workspace relationship was not found")]
    public static partial IGenericMessage DetachWorkspaceRelationshipDetachworkspacerelationshipNotFound(ILogger<T> logger);

    /// <summary>Logs that Workspace membership request was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30004, Level = LogLevel.Warning, Message = "Workspace membership request was not found, or is not visible to the caller", ClientMessage = "Workspace membership request was not found")]
    public static partial IGenericMessage ApproveWorkspaceMembershipRequestNotFound(ILogger<T> logger);

    /// <summary>Logs that Workspace membership request was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30005, Level = LogLevel.Warning, Message = "Workspace membership request was not found, or is not visible to the caller", ClientMessage = "Workspace membership request was not found")]
    public static partial IGenericMessage ApproveWorkspaceMembershipRequestNotFound2(ILogger<T> logger);

    /// <summary>Logs that Workspace member was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30006, Level = LogLevel.Warning, Message = "Workspace member was not found, or is not visible to the caller", ClientMessage = "Workspace member was not found")]
    public static partial IGenericMessage RemoveWorkspaceMemberNotFound(ILogger<T> logger);

    /// <summary>Logs that Workspace resource was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30007, Level = LogLevel.Warning, Message = "Workspace resource was not found, or is not visible to the caller", ClientMessage = "Workspace resource was not found")]
    public static partial IGenericMessage DetachWorkspaceResourceNotFound(ILogger<T> logger);

    /// <summary>Logs that Workspace membership request was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30008, Level = LogLevel.Warning, Message = "Workspace membership request was not found, or is not visible to the caller", ClientMessage = "Workspace membership request was not found")]
    public static partial IGenericMessage DenyWorkspaceMembershipRequestNotFound(ILogger<T> logger);

    /// <summary>Logs that Workspace membership request was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30009, Level = LogLevel.Warning, Message = "Workspace membership request was not found, or is not visible to the caller", ClientMessage = "Workspace membership request was not found")]
    public static partial IGenericMessage DenyWorkspaceMembershipRequestNotFound2(ILogger<T> logger);

    /// <summary>Logs that Workspace relationship was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30010, Level = LogLevel.Warning, Message = "Workspace relationship was not found, or is not visible to the caller", ClientMessage = "Workspace relationship was not found")]
    public static partial IGenericMessage DetachWorkspaceRelationshipNotFound(ILogger<T> logger);

    /// <summary>Logs which of the workspaces a list request selected the caller may view, and how many had no implementation row (FDW-8294).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="selected">How many workspaces the query selected.</param>
    /// <param name="withoutImplementation">How many of them had no implementation row (damaged, or deleted while read).</param>
    /// <param name="viewable">How many of them the caller may view.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 10011, Level = LogLevel.Debug,
        Message = "The workspace list selected {selected} workspaces, {withoutImplementation} with no implementation row; the caller may view {viewable}")]
    public static partial IGenericMessage WorkspaceListSelected(ILogger<T> logger, int selected, int withoutImplementation, int viewable);

    /// <summary>Logs that a data set of a workspace could not be read and is counted as proposed in its readiness (FDW-10742).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSetName">The data set.</param>
    /// <param name="reason">Why it could not be read.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 90012, Level = LogLevel.Warning,
        Message = "Data set '{dataSetName}' could not be read and is counted as proposed in the workspace's readiness: {reason}")]
    public static partial IGenericMessage ReadinessDataSetNotRead(ILogger<T> logger, string dataSetName, string reason);

    /// <summary>Logs that the answer to an update lists none of the workspace's items, because the caller may not see them (FDW-10772).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="reason">The refusal.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 10013, Level = LogLevel.Debug,
        Message = "Workspace '{workspaceName}' was updated; the answer lists none of its items: {reason}")]
    public static partial IGenericMessage UpdatedWorkspaceItemsNotShown(ILogger<T> logger, string workspaceName, string reason);
}
