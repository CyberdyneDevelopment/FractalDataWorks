using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>
/// MessageLogging for making and removing an organization's default workspace (FDW-3668).
/// </summary>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class DefaultWorkspaceLog
{
    /// <summary>Logs that a default workspace is being made.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace's name.</param>
    /// <param name="organizationId">The organization it is the default of.</param>
    /// <param name="tenantId">The tenant it belongs to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11700, Level = LogLevel.Information,
        Message = "Making default workspace '{workspaceName}' of organization {organizationId} in tenant {tenantId}")]
    public static partial IGenericMessage Founding(ILogger logger, string workspaceName, Guid organizationId, Guid tenantId);

    /// <summary>Logs that a default workspace was made.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace's name.</param>
    /// <param name="workspaceId">The workspace's id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11701, Level = LogLevel.Information,
        Message = "Made default workspace '{workspaceName}' ({workspaceId})")]
    public static partial IGenericMessage Founded(ILogger logger, string workspaceName, Guid workspaceId);

    /// <summary>Logs that a default workspace is being removed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceId">The workspace's id.</param>
    /// <param name="tenantId">The tenant it belongs to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11702, Level = LogLevel.Information,
        Message = "Removing default workspace {workspaceId} of tenant {tenantId}")]
    public static partial IGenericMessage Removing(ILogger logger, Guid workspaceId, Guid tenantId);

    /// <summary>Logs that a new thing is being placed in an organization's default workspace (FDW-3692).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="workspaceId">The default workspace it goes in.</param>
    /// <param name="organizationId">The organization whose default workspace that is.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11704, Level = LogLevel.Information,
        Message = "Placing {kind} '{name}' in default workspace {workspaceId} of organization {organizationId}")]
    public static partial IGenericMessage Placing(ILogger logger, string name, string kind, Guid workspaceId, Guid organizationId);

    /// <summary>Logs that a new thing is placed in no workspace because the setting <c>FoundingMakesDefaultWorkspace</c> is off (FDW-4600).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11706, Level = LogLevel.Information,
        Message = "Placing {kind} '{name}' in no workspace: the setting FoundingMakesDefaultWorkspace is off")]
    public static partial IGenericMessage NotPlaced(ILogger logger, string name, string kind);

    /// <summary>Logs that the workspace links of a thing that is being deleted are being retired (FDW-8470).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="count">How many current links it has.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11707, Level = LogLevel.Information,
        Message = "Unplacing {kind} '{name}': retiring {count} workspace link(s)")]
    public static partial IGenericMessage Unplacing(ILogger logger, string name, string kind, int count);

    /// <summary>Logs that a link read in the unit of a delete answers no Id, so it cannot be retired (FDW-8470).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11708, Level = LogLevel.Error,
        Message = "A workspace link of {kind} '{name}' answered no Id, so it cannot be retired and the delete is refused")]
    public static partial IGenericMessage LinkIdNotAnswered(ILogger logger, string name, string kind);

    /// <summary>Logs that a thing whose owner is a workspace already has its one owning link under that workspace, so nothing is written (FDW-8785).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="workspaceId">The workspace that owns it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11709, Level = LogLevel.Information,
        Message = "{kind} '{name}' already lives in its owner, workspace {workspaceId}: no workspace link is written")]
    public static partial IGenericMessage AlreadyOwnedBy(ILogger logger, string name, string kind, Guid workspaceId);

    /// <summary>Logs that a thing whose owner is a workspace is being moved into it: its owning links are retired and one is written (FDW-8785).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="workspaceId">The workspace that owns it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11710, Level = LogLevel.Information,
        Message = "Placing {kind} '{name}' in its owner, workspace {workspaceId}")]
    public static partial IGenericMessage Reowning(ILogger logger, string name, string kind, Guid workspaceId);

    /// <summary>Logs that a thing already owned by the stated workspace had owning links in other workspaces besides, and those are retired so it has one owner (FDW-9475).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="workspaceId">The workspace that keeps it.</param>
    /// <param name="retired">How many other owning links are retired.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11715, Level = LogLevel.Information,
        Message = "{kind} '{name}' is owned by workspace {workspaceId}: its {retired} owning link(s) in other workspaces are retired")]
    public static partial IGenericMessage OtherOwnersRetired(ILogger logger, string name, string kind, Guid workspaceId, int retired);

    /// <summary>Logs that links a delete's own unit could not see are being retired by the platform after the delete committed (FDW-8740).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11711, Level = LogLevel.Information,
        Message = "Looking for links of deleted {kind} '{name}' that the deleting caller's tenant could not see, as the platform")]
    public static partial IGenericMessage UnplacingAsPlatform(ILogger logger, string name, string kind);

    /// <summary>Logs that the platform's retire of the links a deleted thing left in other tenants failed; the delete itself stands (FDW-8740).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="cause">Why the retire failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11712, Level = LogLevel.Error,
        Message = "{kind} '{name}' was deleted, but the links to it that sit in other tenants could not be retired: {cause}",
        ClientMessage = "{name} was deleted, but a link to it in another workspace was not removed; the operator script FDW-8740.sql removes it.")]
    public static partial IGenericMessage OtherTenantLinksNotRetired(ILogger logger, string name, string kind, string cause);

    /// <summary>Logs that the caller's authentication context was swapped for a run in the workspace's tenant.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="tenantId">The tenant the run acts in.</param>
    /// <param name="callerTenantId">The tenant the caller was acting in, or empty when it had none.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11703, Level = LogLevel.Information,
        Message = "Acting in tenant {tenantId} to make its default workspace; the caller was acting in {callerTenantId}")]
    public static partial IGenericMessage ActingInOtherTenant(ILogger logger, Guid tenantId, string callerTenantId);

    /// <summary>Logs that a new thing is being placed in the workspace its write stated, instead of the default one (FDW-9475).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="workspace">The workspace the write stated, by name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11713, Level = LogLevel.Trace,
        Message = "Placing {kind} '{name}' in workspace '{workspace}', which its write states; the default placement does not run")]
    public static partial IGenericMessage PlacingInStated(ILogger logger, string name, string kind, string workspace);

    /// <summary>Logs that a new thing's stated workspace was found and the caller may add to it, so its Owns row is written there (FDW-9475).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="workspace">The workspace the write stated, by name.</param>
    /// <param name="workspaceId">That workspace's Id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11714, Level = LogLevel.Information,
        Message = "Placing {kind} '{name}' in workspace '{workspace}' ({workspaceId}), which its write states")]
    public static partial IGenericMessage PlacedInStated(ILogger logger, string name, string kind, string workspace, Guid workspaceId);

    /// <summary>Logs that a new thing's write stated a workspace, but this host's placement was built with no way to read and judge one, so the thing is not made (FDW-9475).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="workspace">The workspace the write stated, by name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91713, Level = LogLevel.Error,
        Message = "{kind} '{name}' was not made: its write states workspace '{workspace}', and this host's placement cannot read a workspace or ask who may add to it (no service scope, workspace provider or access policy)",
        ClientMessage = "{name} was not made: this server cannot place it in a stated workspace.")]
    public static partial IGenericMessage StatedPlacementUnavailable(ILogger logger, string name, string kind, string workspace);

    /// <summary>Logs that a provider was not limited to a workspace, because this host cannot read one or ask who may view it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspace">The workspace, by name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91717, Level = LogLevel.Error,
        Message = "No provider can be limited to workspace '{workspace}': this host's placement cannot read a workspace or ask who may view it (no service scope, workspace provider or access policy)",
        ClientMessage = "This server cannot read workspace '{workspace}'")]
    public static partial IGenericMessage WorkspaceReadUnavailable(ILogger logger, string workspace);
}
