using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>MessageLogging for the routes that read what a workspace holds and which workspaces own a resource (FDW-9475).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WSPACEROUTES")]
public static partial class WorkspaceResourceRoutesLog<T>
{
    /// <summary>Logs that a workspace's resources are being listed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspace">The workspace, by name.</param>
    /// <param name="relationship">The relationship asked for, or empty for every one.</param>
    /// <param name="resourceType">The kind asked for, or empty for every one.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 10001, Level = LogLevel.Trace,
        Message = "Listing the resources of workspace '{workspace}' (relationship '{relationship}', kind '{resourceType}')")]
    public static partial IGenericMessage ListingResources(ILogger<T> logger, string workspace, string relationship, string resourceType);

    /// <summary>Logs that a workspace the caller may not view was listed as holding nothing, so its name cannot be confirmed by probing.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspace">The workspace, by name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 10002, Level = LogLevel.Debug,
        Message = "Workspace '{workspace}' is absent or hidden from the caller; its resources are listed as none")]
    public static partial IGenericMessage ResourcesHidden(ILogger<T> logger, string workspace);

    /// <summary>Logs that a workspace's resources were listed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspace">The workspace, by name.</param>
    /// <param name="count">How many rows matched, before paging.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11001, Level = LogLevel.Information,
        Message = "Listed {count} resource(s) of workspace '{workspace}'")]
    public static partial IGenericMessage ResourcesListed(ILogger<T> logger, string workspace, int count);

    /// <summary>Logs that the workspaces owning a resource are being read.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="resourceType">The resource's kind.</param>
    /// <param name="resourceId">The resource's Id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 10003, Level = LogLevel.Trace,
        Message = "Reading the workspaces that own {resourceType} {resourceId}")]
    public static partial IGenericMessage ReadingOwners(ILogger<T> logger, string resourceType, Guid resourceId);

    /// <summary>Logs that an owning workspace the caller may not view was left out of the answer, unnamed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="resourceType">The resource's kind.</param>
    /// <param name="resourceId">The resource's Id.</param>
    /// <param name="workspaceId">The workspace left out.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 10004, Level = LogLevel.Debug,
        Message = "An owner of {resourceType} {resourceId}, workspace {workspaceId}, is hidden from the caller and is left out")]
    public static partial IGenericMessage OwnerLeftOut(ILogger<T> logger, string resourceType, Guid resourceId, Guid workspaceId);

    /// <summary>Logs that the workspaces owning a resource were answered.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="resourceType">The resource's kind.</param>
    /// <param name="resourceId">The resource's Id.</param>
    /// <param name="count">How many owners the caller may see.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11002, Level = LogLevel.Information,
        Message = "Answered {count} owning workspace(s) of {resourceType} {resourceId}")]
    public static partial IGenericMessage OwnersListed(ILogger<T> logger, string resourceType, Guid resourceId, int count);

    /// <summary>Logs that the caller acts in no tenant, so no resource's owners can be read for it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="resourceType">The resource's kind.</param>
    /// <param name="resourceId">The resource's Id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 50001, Level = LogLevel.Warning,
        Message = "The owners of {resourceType} {resourceId} were not read: the caller acts in no tenant",
        ClientMessage = "Sign in to a tenant to see who owns {resourceType} {resourceId}.")]
    public static partial IGenericMessage OwnersCallerHasNoTenant(ILogger<T> logger, string resourceType, Guid resourceId);

    /// <summary>Logs that an attach as owned reads which other workspaces own the thing now, to ask the caller may change each (FDW-9475).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The thing's kind.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="others">How many other workspaces own it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 10005, Level = LogLevel.Trace,
        Message = "{kind} {resourceId} is owned by {others} other workspace(s); each must be one the caller may change for the attach as owned to move it")]
    public static partial IGenericMessage CheckingCurrentOwners(ILogger<T> logger, string kind, Guid resourceId, int others);

    /// <summary>Logs that an attach as owned is refused because a workspace that owns the thing now is hidden from the caller.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The thing's kind.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="ownerId">The owning workspace the caller cannot see.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 10006, Level = LogLevel.Debug,
        Message = "{kind} {resourceId} is owned by workspace {ownerId}, which the caller cannot see; ownership is not moved")]
    public static partial IGenericMessage CurrentOwnerHidden(ILogger<T> logger, string kind, Guid resourceId, Guid ownerId);

    /// <summary>Logs that an attach as owned is refused because the caller may not change a workspace that owns the thing now.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The thing's kind.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="ownerId">The owning workspace the caller may not change.</param>
    /// <param name="reason">Why the caller may not change it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 10007, Level = LogLevel.Debug,
        Message = "{kind} {resourceId} is owned by workspace {ownerId}, which the caller may not change; ownership is not moved: {reason}")]
    public static partial IGenericMessage CurrentOwnerNotWritable(ILogger<T> logger, string kind, Guid resourceId, Guid ownerId, string reason);

    /// <summary>Logs that an attach as owned moves a thing's ownership: from the workspaces that own it now, to the one it attaches to, by whom.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The thing's kind.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="from">The workspaces it is moved from, by Id.</param>
    /// <param name="to">The workspace it is moved to.</param>
    /// <param name="who">The user who moves it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information,
        Message = "Moving ownership of {kind} {resourceId} from workspace(s) {from} to workspace {to}, by user {who}")]
    public static partial IGenericMessage OwnershipMoving(ILogger<T> logger, string kind, Guid resourceId, string from, Guid to, Guid who);
}
