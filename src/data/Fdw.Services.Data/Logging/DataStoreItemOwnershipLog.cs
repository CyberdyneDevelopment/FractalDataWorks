using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// MessageLogging for the owner of a path or a container of a shared data store (FDW-6967): one method and code per reason, the code is the number.
/// </summary>
/// <remarks>
/// A code's number chooses the answer's status (<c>Category = Id / 10000</c>): a refusal of a caller who is known is in the Forbidden category
/// (101760-101764, 403), and only <see cref="CallerUnresolved"/>, about who the caller is, is in the Auth category (51761, 401).
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataStoreItemOwnershipLog<T>
{
    /// <summary>Logs that a workspace was made the owner of a path or a container.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The owning workspace.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11760, Level = LogLevel.Information, Message = "Workspace '{workspaceName}' now owns '{item}'")]
    public static partial IGenericMessage OwnerAssigned(ILogger<T> logger, string item, string workspaceName);

    /// <summary>Logs that a path or a container was given back to its store.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The workspace that owned it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11761, Level = LogLevel.Information, Message = "'{item}' was released by workspace '{workspaceName}' and is the store's again")]
    public static partial IGenericMessage OwnerReleased(ILogger<T> logger, string item, string workspaceName);

    /// <summary>Logs whose scope decided a write of a path or a container.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="scope">The workspace that owns it, or the store.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11762, Level = LogLevel.Debug, Message = "A write of '{item}' is decided at the scope of {scope}")]
    public static partial IGenericMessage WriteDecidedAt(ILogger<T> logger, string item, string scope);

    /// <summary>Traces the registration of the path and container ownership service.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11763, Level = LogLevel.Trace, Message = "Registered the data store path and container ownership service")]
    public static partial IGenericMessage Registered(ILogger<T> logger);

    /// <summary>Refuses an owner of a data store that is not there.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="storeName">The data store named.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31760, Level = LogLevel.Warning, Message = "Data store '{storeName}' was not found",
        ClientMessage = "Data store '{storeName}' was not found.")]
    public static partial IGenericMessage StoreNotFound(ILogger<T> logger, string storeName);

    /// <summary>Refuses an owner of a path the store does not have.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="storeName">The data store.</param>
    /// <param name="pathName">The path named.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31761, Level = LogLevel.Warning, Message = "Data store '{storeName}' has no path '{pathName}'",
        ClientMessage = "Data store '{storeName}' has no path '{pathName}'.")]
    public static partial IGenericMessage PathNotFound(ILogger<T> logger, string storeName, string pathName);

    /// <summary>Refuses an owner of a container the path does not have.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="storeName">The data store.</param>
    /// <param name="pathName">The path.</param>
    /// <param name="containerName">The container named.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31762, Level = LogLevel.Warning, Message = "Path '{pathName}' of data store '{storeName}' has no container '{containerName}'",
        ClientMessage = "Path '{pathName}' of data store '{storeName}' has no container '{containerName}'.")]
    public static partial IGenericMessage ContainerNotFound(ILogger<T> logger, string storeName, string pathName, string containerName);

    /// <summary>Refuses an owner that is a workspace that is not there.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace named.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31763, Level = LogLevel.Warning, Message = "Workspace '{workspaceName}' was not found",
        ClientMessage = "Workspace '{workspaceName}' was not found.")]
    public static partial IGenericMessage WorkspaceNotFound(ILogger<T> logger, string workspaceName);

    /// <summary>Refuses an owner for a path or a container another workspace owns.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="ownerName">The workspace that owns it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41760, Level = LogLevel.Warning, Message = "'{item}' is owned by workspace '{ownerName}'; it must be released before another workspace owns it",
        ClientMessage = "'{item}' is owned by workspace '{ownerName}'. It must be released before another workspace can own it.")]
    public static partial IGenericMessage OwnedByAnother(ILogger<T> logger, string item, string ownerName);

    /// <summary>Refuses an owner that is a workspace of another tenant than the store's.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The workspace named.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41761, Level = LogLevel.Warning, Message = "Workspace '{workspaceName}' cannot own '{item}': it belongs to another tenant than the store",
        ClientMessage = "Workspace '{workspaceName}' belongs to another tenant than the store, so it cannot own '{item}'.")]
    public static partial IGenericMessage WorkspaceNotInStoreTenant(ILogger<T> logger, string item, string workspaceName);

    /// <summary>Refuses a release of a path or a container that has no owner of its own.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41762, Level = LogLevel.Warning, Message = "'{item}' has no owner of its own to release",
        ClientMessage = "'{item}' has no owner of its own to release.")]
    public static partial IGenericMessage NotOwned(ILogger<T> logger, string item);

    /// <summary>Refuses a write of an unowned path or container to a caller the store's rule refuses.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="permission">The store's permission the caller does not hold.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 101760, Level = LogLevel.Warning, Message = "'{item}' belongs to its store and the caller does not hold '{permission}'",
        ClientMessage = "'{item}' belongs to its data store, and changing it needs the permission '{permission}'.")]
    public static partial IGenericMessage StorePermissionMissing(ILogger<T> logger, string item, string permission);

    /// <summary>Refuses a write by a caller who could not be resolved.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 51761, Level = LogLevel.Warning, Message = "A write of '{item}' was refused: the caller is not signed in",
        ClientMessage = "Sign in to change '{item}'.")]
    public static partial IGenericMessage CallerUnresolved(ILogger<T> logger, string item);

    /// <summary>Fails a read that finds more than one workspace owning a path or a container.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="count">How many owner rows were found.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91760, Level = LogLevel.Error, Message = "'{item}' has {count} owner rows; one owner is the rule and none is picked",
        ClientMessage = "'{item}' is recorded with more than one owner, so who decides its writes cannot be told.")]
    public static partial IGenericMessage OwnerAmbiguous(ILogger<T> logger, string item, int count);

    /// <summary>Fails a write whose touched paths and containers cannot be told.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="ex">Why the stored and written store could not be compared.</param>
    /// <param name="storeName">The data store being written.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91762, Level = LogLevel.Error, Message = "A write of data store '{storeName}' was refused: the paths and containers it changes could not be told",
        ClientMessage = "The change to data store '{storeName}' was not saved: what it changes could not be told.")]
    public static partial IGenericMessage ChangeNotCompared(ILogger<T> logger, Exception ex, string storeName);

    /// <summary>Fails a write of a data store that is not there to compare with.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="storeId">The data store's Id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31764, Level = LogLevel.Warning, Message = "Data store '{storeId}' was not found to compare a write with",
        ClientMessage = "The data store was not found.")]
    public static partial IGenericMessage StoreNotFoundForWrite(ILogger<T> logger, string storeId);

    /// <summary>Logs how many scopes decided a write of a data store.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="storeName">The data store being written.</param>
    /// <param name="items">How many paths and containers the write touches.</param>
    /// <param name="scopes">How many scopes decided it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11764, Level = LogLevel.Debug, Message = "A write of data store '{storeName}' touches {items} path(s) and container(s), decided at {scopes} scope(s)")]
    public static partial IGenericMessage WriteDecided(ILogger<T> logger, string storeName, int items, int scopes);

    /// <summary>Fails a read whose owner row names a workspace that cannot be read.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceId">The workspace the owner row names.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91761, Level = LogLevel.Error, Message = "The owner row of '{item}' names workspace '{workspaceId}', which could not be read",
        ClientMessage = "The workspace that owns '{item}' could not be read.")]
    public static partial IGenericMessage OwnerWorkspaceMissing(ILogger<T> logger, string item, string workspaceId);

    /// <summary>Logs that a platform administrator who is no member of the owner was allowed to write an owned path or container.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The owning workspace.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11765, Level = LogLevel.Information,
        Message = "User '{userId}' may write '{item}', owned by workspace '{workspaceName}', by the platform administrator's owner override")]
    public static partial IGenericMessage OverrideAllowed(ILogger<T> logger, string userId, string item, string workspaceName);

    /// <summary>Refuses a non-member who would give someone standing in a workspace that owns items, where the setting refuses (FDW-8121).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="settingName">The setting.</param>
    /// <param name="value">The setting's value in force.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 101764, Level = LogLevel.Warning,
        Message = "Workspace '{workspaceName}' owns data, and setting '{settingName}' is '{value}': only a member of it may give someone standing in it",
        ClientMessage = "Workspace '{workspaceName}' owns data, and the setting '{settingName}' is '{value}': only a member of it may add a member to it or change who may join.")]
    public static partial IGenericMessage StandingRefused(ILogger<T> logger, string workspaceName, string settingName, string value);

    /// <summary>Logs that an owner row whose path or container no data store holds was released with the rest (FDW-8121).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace whose row it is.</param>
    /// <param name="kind">The kind the row states.</param>
    /// <param name="itemId">The Id the row owns.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11768, Level = LogLevel.Information,
        Message = "Workspace '{workspaceName}' releases an owner row of {kind} '{itemId}', which no data store of its tenant holds")]
    public static partial IGenericMessage StaleOwnerRowReleased(ILogger<T> logger, string workspaceName, string kind, string itemId);

    /// <summary>Fails a release by a workspace that states no tenant, so the data stores of what it owns cannot be read (FDW-8121).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91766, Level = LogLevel.Error,
        Message = "Workspace '{workspaceName}' states no tenant, so who may release what it owns cannot be decided",
        ClientMessage = "The change to workspace '{workspaceName}' was not made: who may release what it owns could not be decided.")]
    public static partial IGenericMessage ReleasingWorkspaceWithoutTenant(ILogger<T> logger, string workspaceName);

    /// <summary>Fails a release whose item's owner row, read for the data store, is not this workspace's (FDW-8121).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The workspace releasing it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91767, Level = LogLevel.Error,
        Message = "Workspace '{workspaceName}' releases '{item}', but the owners read for its data store do not state that workspace owns it",
        ClientMessage = "The change to workspace '{workspaceName}' was not made: who owns '{item}' could not be confirmed.")]
    public static partial IGenericMessage OwnerRowNotRead(ILogger<T> logger, string item, string workspaceName);

    /// <summary>Logs that what one write changes past an owner was recorded.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="changes">What is written and whose it is.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11766, Level = LogLevel.Information, Message = "Recorded the write user '{userId}' makes past the owner: {changes}")]
    public static partial IGenericMessage WriteRecorded(ILogger<T> logger, string userId, string changes);

    /// <summary>Logs that a caller who is no member of the owner was allowed to write an owned path or container by the setting for such writes.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The owning workspace.</param>
    /// <param name="settingName">The setting.</param>
    /// <param name="value">The setting's value in force.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11767, Level = LogLevel.Information,
        Message = "User '{userId}', no member of workspace '{workspaceName}', may write '{item}': setting '{settingName}' is '{value}'")]
    public static partial IGenericMessage NonMemberWriteAllowed(
        ILogger<T> logger, string userId, string item, string workspaceName, string settingName, string value);

    /// <summary>Refuses a write by a caller who is no member of the owner where the setting for such writes refuses them.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The owning workspace.</param>
    /// <param name="settingName">The setting.</param>
    /// <param name="value">The setting's value in force.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 101763, Level = LogLevel.Warning,
        Message = "'{item}' is owned by workspace '{workspaceName}', and setting '{settingName}' is '{value}': only a member of that workspace may change it",
        ClientMessage = "'{item}' is owned by workspace '{workspaceName}', and the setting '{settingName}' is '{value}': only a member of that workspace may change it.")]
    public static partial IGenericMessage NonMemberWriteRefused(ILogger<T> logger, string item, string workspaceName, string settingName, string value);

    /// <summary>Fails a write by a non-member whose setting could not be read: no value is assumed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="settingName">The setting.</param>
    /// <param name="reason">Why it could not be read.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71765, Level = LogLevel.Error,
        Message = "Whether a non-member of an owner may write could not be decided: setting '{settingName}' could not be read: {reason}",
        ClientMessage = "Whether you may change this item could not be decided: the setting '{settingName}' could not be read.")]
    public static partial IGenericMessage NonMemberWriteSettingUnread(ILogger<T> logger, string settingName, string reason);

    /// <summary>Fails a write by a non-member whose setting states a value that is none of the choices.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="settingName">The setting.</param>
    /// <param name="value">The value stated.</param>
    /// <param name="choices">The values it may state.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91764, Level = LogLevel.Error,
        Message = "Setting '{settingName}' is '{value}', which is not one of {choices}",
        ClientMessage = "Whether you may change this item could not be decided: the setting '{settingName}' is '{value}', which is not one of {choices}.")]
    public static partial IGenericMessage NonMemberWriteSettingUnknown(ILogger<T> logger, string settingName, string value, string choices);

    /// <summary>Fails a write past an owner whose record could not be kept: the write is not made.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="changes">What was to be written and whose it is.</param>
    /// <param name="reason">Why the record was not kept.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71760, Level = LogLevel.Error,
        Message = "The write by user '{userId}' past the owner was not made because its record could not be kept ({changes}): {reason}",
        ClientMessage = "The change was not made: the record of a change by someone outside the owning workspace could not be kept.")]
    public static partial IGenericMessage WriteNotRecorded(ILogger<T> logger, string userId, string changes, string reason);

    /// <summary>Logs that a write past an owner failed after it was recorded.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="changes">What was to be written and whose it is.</param>
    /// <param name="reason">Why the write failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71761, Level = LogLevel.Error,
        Message = "The write by user '{userId}' past the owner failed after it was recorded ({changes}): {reason}")]
    public static partial IGenericMessage RecordedWriteFailed(ILogger<T> logger, string userId, string changes, string reason);

    /// <summary>Logs that the record of a failed write past an owner could not be marked as failed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="changes">What was to be written and whose it is.</param>
    /// <param name="reason">Why the entry that marks it was not kept.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71762, Level = LogLevel.Error,
        Message = "The failed write by user '{userId}' past the owner could not be marked in the audit, which still states it as made ({changes}): {reason}")]
    public static partial IGenericMessage WriteFailureNotRecorded(ILogger<T> logger, string userId, string changes, string reason);

    /// <summary>Answers that the owning workspace's rule does not let the caller change what it owns, for a read that asks without writing (FDW-8015).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="item">The path or container, as store/path[/container].</param>
    /// <param name="workspaceName">The owning workspace.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 101762, Level = LogLevel.Debug, Message = "The caller may not change '{item}' at the scope of its owner, workspace '{workspaceName}'")]
    public static partial IGenericMessage OwnerRuleRefused(ILogger<T> logger, string item, string workspaceName);

    /// <summary>Fails a read whose owning workspace belongs to an organization that cannot be read (FDW-8015).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The owning workspace.</param>
    /// <param name="organizationId">The organization its row gives.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91763, Level = LogLevel.Error,
        Message = "Workspace '{workspaceName}' belongs to organization '{organizationId}', which could not be read",
        ClientMessage = "The organization of workspace '{workspaceName}' could not be read.")]
    public static partial IGenericMessage OwnerOrganizationMissing(ILogger<T> logger, string workspaceName, string organizationId);
}
