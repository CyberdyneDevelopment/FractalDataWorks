using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

using Fdw.Services.Data.Abstractions;
namespace Fdw.Services.Configuration.Logging;

/// <summary>
/// MessageLogging for the configuration providers' operations.
/// </summary>
/// <remarks>
/// The SERVICES numbers are shared with the other Log classes of the services packages, so a new message takes a number none of them has.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SERVICES")]
public static partial class DefaultConfigurationProviderLog<T>
{
    // ── Trace (9360-9362) ──

    /// <summary>
    /// Logs the result of a system-scope lookup for a configuration type by name.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name being looked up.</param>
    /// <param name="name">The name of the configuration being looked up.</param>
    /// <param name="result">The outcome of the system lookup.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11000, Level = LogLevel.Trace,
        Message = "System lookup for {typeName} '{name}': {result}")]
    public static partial IGenericMessage SystemLookup(ILogger<T> logger, string typeName, string name, string result);

    /// <summary>
    /// Logs the result of a user-cache lookup for a configuration type by name.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name being looked up.</param>
    /// <param name="name">The name of the configuration being looked up.</param>
    /// <param name="result">The outcome of the user-cache lookup.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "User cache lookup for {typeName} '{name}': {result}")]
    public static partial IGenericMessage UserCacheLookup(ILogger<T> logger, string typeName, string name, string result);

    // ── DomainConfigurationProviderBase read/write (11014-11020) ──
    // Get/Find/Save/Delete had no logging at all on their successful path -- a miss was
    // indistinguishable from a hit, since neither logged anything. This is the shared machinery
    // every domain provider (RoleConfigurationProvider, PermissionConfigurationProvider, etc.)
    // reads and writes through, so its silence was every domain's silence.

    /// <summary>No domain row exists under the key a read was asked for.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name or id that was looked up.</param>
    [MessageLogging(EventId = 31062, Level = LogLevel.Trace,
        Message = "No {typeName} domain row found for '{key}'",
        ClientMessage = "No {typeName} domain row found for '{key}'")]
    public static partial IGenericMessage DomainRowNotFound(ILogger<T> logger, string typeName, string key);

    /// <summary>Logs a record that is one member saved under the name of another.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The configuration type.</param>
    /// <param name="name">The name the other member carries.</param>
    /// <param name="recordId">The Id the record carries, which names a different member.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41061, Level = LogLevel.Warning,
        Message = "{typeName} {recordId} cannot be saved as '{name}': another {typeName} already carries that name",
        ClientMessage = "The name '{name}' is already carried by another {typeName}")]
    public static partial IGenericMessage NameHeldByAnotherMember(ILogger<T> logger, string typeName, string name, Guid recordId);

    /// <summary>Logs a save by name whose name a member of another tenant has (FDW-10939).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The configuration type.</param>
    /// <param name="name">The name.</param>
    /// <param name="holderId">The Id of the member that has the name.</param>
    /// <param name="holderTenantId">The tenant of that member.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41065, Level = LogLevel.Warning,
        Message = "{typeName} '{name}' is not saved: {holderId} of tenant {holderTenantId} has the name, and the record does not carry its Id",
        ClientMessage = "The name '{name}' is taken by a {typeName} of another tenant. Save it with its Id to change it, or use another name.")]
    public static partial IGenericMessage NameHeldInAnotherTenant(ILogger<T> logger, string typeName, string name, Guid holderId, Guid holderTenantId);

    /// <summary>Logs a write that would give two shared rows one name (FDW-10905).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tableName">The domain table.</param>
    /// <param name="name">The name.</param>
    /// <param name="otherId">The Id of the shared row that has the name.</param>
    /// <param name="otherTenantId">The tenant of that row.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41064, Level = LogLevel.Warning,
        Message = "{tableName} '{name}' is not saved: every tenant reads the row {otherId} of tenant {otherTenantId}, which has the same name",
        ClientMessage = "The name '{name}' is taken by {tableName} {otherId} of tenant {otherTenantId}, which every tenant reads. Rename or delete that one first, or use another name.")]
    public static partial IGenericMessage NameHeldBySharedRow(ILogger<T> logger, string tableName, string name, Guid otherId, Guid otherTenantId);

    /// <summary>Logs that a delete named a row the provider does not hold. The delete fails; a row that is not there is not deleted.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name or id the delete was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31060, Level = LogLevel.Warning,
        Message = "{typeName} '{key}' was not found, so there is nothing to delete",
        ClientMessage = "{typeName} '{key}' was not found, so there is nothing to delete")]
    public static partial IGenericMessage DeleteTargetNotFound(ILogger<T> logger, string typeName, string key);

    /// <summary>Logs that a member which was there when a reread began could not be read whole, because another change replaced or removed it.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The member's durable id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41062, Level = LogLevel.Warning,
        Message = "{typeName} '{key}' was replaced or removed by another change while it was being read, so nothing is done with it",
        ClientMessage = "It was changed by someone else at the same time, so nothing was done. Send it again.")]
    public static partial IGenericMessage ChangedWhileRead(ILogger<T> logger, string typeName, string key);

    /// <summary>Logs that an update named a member the provider does not hold. The update fails; an update never creates a member.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name the update was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31061, Level = LogLevel.Warning,
        Message = "{typeName} '{key}' was not found, so there is nothing to update",
        ClientMessage = "{typeName} '{key}' was not found, so there is nothing to update")]
    public static partial IGenericMessage UpdateTargetNotFound(ILogger<T> logger, string typeName, string key);

    /// <summary>Logs that a create named a member the provider already holds. The create fails; a create never replaces a member.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name the create was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 40001, Level = LogLevel.Warning,
        Message = "{typeName} '{key}' already exists, so it is not created",
        ClientMessage = "{typeName} '{key}' already exists, so it is not created")]
    public static partial IGenericMessage CreateTargetExists(ILogger<T> logger, string typeName, string key);

    /// <summary>
    /// Logs that a save of a member no row held was refused by the store because another request made that member first, after this save read that there was
    /// none (FDW-9487). A read takes no lock under READ_COMMITTED_SNAPSHOT, so two saves of one new name both read none; the table's unique index takes the first
    /// and refuses the second. The save is not made; sending it again finds the member and replaces it.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name the save was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 42024, Level = LogLevel.Warning,
        Message = "{typeName} '{key}' was made by another request while this save was being written, so this save is not made",
        ClientMessage = "{typeName} '{key}' was changed by someone else at the same time, so your change was not made. Send it again.")]
    public static partial IGenericMessage SaveMadeConcurrently(ILogger<T> logger, string typeName, string key);

    /// <summary>Logs that the insert of a new member's domain row was refused by the store as a conflict, so the provider answers in the member's own terms (FDW-9487).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name the write was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11249, Level = LogLevel.Debug,
        Message = "The domain row of new {typeName} '{key}' was refused by the store as a conflict: another request made the member after this write read none")]
    public static partial IGenericMessage MintRefusedAsConflict(ILogger<T> logger, string typeName, string key);

    /// <summary>
    /// Logs that a write which kept a member's domain row found, after writing the implementation, that another request had replaced that row's version
    /// since this write read it (FDW-9487). The implementation would hang from a retired row, so the write is refused and its unit rolls back.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name the write was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 42025, Level = LogLevel.Warning,
        Message = "{typeName} '{key}' was changed by another request while this write was being made, so this write is not made",
        ClientMessage = "{typeName} '{key}' was changed by someone else at the same time, so your change was not made. Send it again.")]
    public static partial IGenericMessage MemberReplacedConcurrently(ILogger<T> logger, string typeName, string key);

    /// <summary>Traces that a write which kept a member's domain row and retired no implementation row found the row still current: the member had no implementation, which this write repaired.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name the write was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11257, Level = LogLevel.Trace,
        Message = "{typeName} '{key}' kept its domain row and replaced no implementation row; the row is still current, so the member had none")]
    public static partial IGenericMessage ReusedRowStillCurrent(ILogger<T> logger, string typeName, string key);

    /// <summary>
    /// Traces a write that claimed the member it writes (FDW-9487): the member's current domain row is read under an update lock held until
    /// the unit ends, and it is the version the write read, so the write goes on and a second write of the member waits for this one.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The member's name.</param>
    /// <param name="table">The domain table the claimed row is in.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11258, Level = LogLevel.Trace,
        Message = "{typeName} '{key}' is claimed: its current row in {table} is held until this write's unit ends")]
    public static partial IGenericMessage MemberClaimed(ILogger<T> logger, string typeName, string key, string table);

    /// <summary>
    /// Logs that the retire of a member's domain row answered rows that share no field with the row the write read, so the provider cannot tell whether it
    /// closed the version it read (FDW-9487). The container's configuration states the key fields a retire answers; the write is refused and its unit rolls back.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="key">The name the write was asked for.</param>
    /// <param name="container">The domain container.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61053, Level = LogLevel.Error,
        Message = "The retire of {typeName} '{key}' in '{container}' answered no field the write read, so whether it closed the version read cannot be told")]
    public static partial IGenericMessage RetireNotComparable(ILogger<T> logger, string typeName, string key, string container);

    /// <summary>Logs that a record holds a tree of its own type but its implementation container declares no Foreign key to the domain's durable Id to hang it from.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="container">The implementation container that was searched.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61080, Level = LogLevel.Error,
        Message = "{typeName} holds a list of its own type, but container '{container}' declares no Foreign key to the domain's Logical key to hang its members from")]
    public static partial IGenericMessage TreeLinkNotDeclared(ILogger<T> logger, string typeName, string container);

    /// <summary>Logs that a record holds a tree of its own type and its implementation container declares more than one Foreign key to the domain's durable Id.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="container">The implementation container that was searched.</param>
    /// <param name="count">How many such keys it declares.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61081, Level = LogLevel.Error,
        Message = "{typeName} holds a list of its own type, but container '{container}' declares {count} Foreign keys to the domain's Logical key; which one holds the parent is not configured")]
    public static partial IGenericMessage TreeLinkAmbiguous(ILogger<T> logger, string typeName, string container, int count);

    /// <summary>Logs that the Foreign key a tree hangs from names a field the record does not carry.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The record type.</param>
    /// <param name="column">The field the key names.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61082, Level = LogLevel.Error,
        Message = "{typeName} is hung as a tree from field '{column}', which the record does not carry")]
    public static partial IGenericMessage TreeLinkNotOnRecord(ILogger<T> logger, string typeName, string column);

    /// <summary>Logs that the parent links of a tree lead back to a member already on the way down.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The record type.</param>
    /// <param name="name">The member the cycle was met at.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61083, Level = LogLevel.Error,
        Message = "{typeName} '{name}' is its own ancestor: the parent links of the tree form a cycle")]
    public static partial IGenericMessage TreeCycle(ILogger<T> logger, string typeName, string name);

    /// <summary>Refuses a read as of a past instant of a record that holds a tree, whose members are not read as of that instant.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The record type.</param>
    /// <param name="name">The record asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91718, Level = LogLevel.Warning,
        Message = "{typeName} '{name}' holds a tree and was asked for as of a past instant; its members are not read as of that instant",
        ClientMessage = "{typeName} '{name}' holds a tree, and a tree cannot be read as of a past instant; read the current one")]
    public static partial IGenericMessage TreeAsOfNotSupported(ILogger<T> logger, string typeName, string name);

    /// <summary>Refuses a read as of a past instant of a record whose members are filled from another domain, which has no as-of read.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The record type.</param>
    /// <param name="name">The record asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21081, Level = LogLevel.Warning,
        Message = "{typeName} '{name}' is filled from another domain and was asked for as of a past instant; that domain has no as-of read",
        ClientMessage = "{typeName} '{name}' holds text that is read from another table, and it cannot be read as of a past instant; read the current one")]
    public static partial IGenericMessage ReadObserverAsOfNotSupported(ILogger<T> logger, string typeName, string name);

    /// <summary>Logs that a record read without the members another domain supplies was handed to a save, which refuses it.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The record type.</param>
    /// <param name="name">The record's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21082, Level = LogLevel.Warning,
        Message = "{typeName} '{name}' was read without the members another domain supplies and is not saved: its empty member would remove their stored text; read the record whole before saving it",
        ClientMessage = "{typeName} '{name}' was read without the text kept in another table, so saving it would remove that text; read the record whole before saving it")]
    public static partial IGenericMessage RecordReadWithoutFillNotSaved(ILogger<T> logger, string typeName, string name);

    /// <summary>Logs that the read of every member of a domain, made to hang a tree, returned no result.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91105, Level = LogLevel.Error, Message = "The read of every {typeName} member, made to hang a tree, returned no result")]
    public static partial IGenericMessage DomainListReturnedNoResult(ILogger<T> logger, string typeName);

    /// <summary>An implementation table a list search reaches is not declared exactly once in the domain's data store (FDW-8168).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The domain record listed.</param>
    /// <param name="container">The implementation table its provider declares a search of.</param>
    /// <param name="dataStore">The domain's data store.</param>
    /// <param name="count">How many times the store declares the table.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61085, Level = LogLevel.Error,
        Message = "The {typeName} list searches the table {container}, which the data store {dataStore} declares {count} time(s); a search finds it by name, so it must be declared exactly once",
        ClientMessage = "The list cannot be searched: its configuration is incomplete")]
    public static partial IGenericMessage ImplementationSearchContainerNotDeclared(ILogger<T> logger, string typeName, string container, string dataStore, int count);

    /// <summary>An implementation table a list search reaches does not declare exactly one key that references the domain table (FDW-8168).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The domain record listed.</param>
    /// <param name="container">The implementation table its provider declares a search of.</param>
    /// <param name="domainTable">The domain table.</param>
    /// <param name="count">How many of its keys reference the domain table.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61086, Level = LogLevel.Error,
        Message = "The {typeName} list searches the table {container}, which declares {count} key(s) that reference the domain table {domainTable}; exactly one is needed to join them",
        ClientMessage = "The list cannot be searched: its configuration is incomplete")]
    public static partial IGenericMessage ImplementationSearchKeyNotDeclared(ILogger<T> logger, string typeName, string container, string domainTable, int count);

    /// <summary>A domain row was found and its implementation composed.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="name">The domain row's name.</param>
    /// <param name="id">The domain row's logical id.</param>
    /// <param name="implementation">The Implementation the row named.</param>
    [MessageLogging(EventId = 11015, Level = LogLevel.Trace,
        Message = "Composed {typeName} '{name}' ({id}) from Implementation '{implementation}'")]
    public static partial IGenericMessage DomainRowComposed(
        ILogger<T> logger, string typeName, string name, Guid id, string implementation);

    /// <summary>A bulk read composed every current, non-deleted row for the domain.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="rowCount">How many domain rows were read.</param>
    /// <param name="composedCount">How many composed successfully (may be fewer, if a row named an
    /// implementation with no value to return -- see <see cref="ImplementationProviderBase{TConfiguration,TContract}"/>).</param>
    [MessageLogging(EventId = 11016, Level = LogLevel.Trace,
        Message = "Composed {composedCount} of {rowCount} {typeName} row(s)")]
    public static partial IGenericMessage DomainListComposed(
        ILogger<T> logger, string typeName, int rowCount, int composedCount);

    /// <summary>A domain row and its implementation were written.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="name">The name it was saved under.</param>
    /// <param name="id">The domain row's logical id -- newly minted if this was the first save.</param>
    /// <param name="domainRowAction">Whether the domain row was minted new or an existing one reused.</param>
    [MessageLogging(EventId = 11017, Level = LogLevel.Information,
        Message = "Saved {typeName} '{name}' ({id}) -- domain row {domainRowAction}")]
    public static partial IGenericMessage DomainRowSaved(
        ILogger<T> logger, string typeName, string name, Guid id, string domainRowAction);

    /// <summary>A member was to be placed, but the host registers no placement, so it is not made (FDW-3692).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the member is.</param>
    /// <param name="name">The member's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61095, Level = LogLevel.Error,
        Message = "{kind} '{name}' was not made: its members are placed in a workspace when they are made, and this host registers no placement")]
    public static partial IGenericMessage PlacementUnavailable(ILogger<T> logger, string kind, string name);

    /// <summary>A member is deleted on a host that registers no placement: the host keeps no workspace links, so it has none to take away (FDW-8470).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the member is.</param>
    /// <param name="name">The member's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11712, Level = LogLevel.Trace,
        Message = "{kind} '{name}' is deleted on a host that registers no placement: the host keeps no workspace links, so none is taken away")]
    public static partial IGenericMessage UnplacementNotKept(ILogger<T> logger, string kind, string name);

    /// <summary>A workspace stops owning a member on a host that registers no placement: the host keeps no workspace links, so it has none to end (FDW-11068).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the member is.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="workspaceId">The workspace that owned it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11715, Level = LogLevel.Trace,
        Message = "{kind} '{name}' is no longer owned by workspace {workspaceId} on a host that registers no placement: the host keeps no workspace links, so none is ended")]
    public static partial IGenericMessage OwnershipNotKept(ILogger<T> logger, string kind, string name, Guid workspaceId);

    /// <summary>A member was to be put in an app, or an app's members were asked for, on a host that has no apps (FDW-10000).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app that was asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21713, Level = LogLevel.Error,
        Message = "The app '{app}' was not used: this host has no apps. Reference Fdw.Services.Apps in the host to put things in an app")]
    public static partial IGenericMessage AppLinksUnavailable(ILogger<T> logger, string app);

    /// <summary>A member is deleted on a host that has no apps: it keeps no app links, so it has none to take away (FDW-10000).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the member is.</param>
    /// <param name="name">The member's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11714, Level = LogLevel.Trace,
        Message = "{kind} '{name}' is deleted on a host that has no apps: it keeps no app links, so none is taken away")]
    public static partial IGenericMessage AppLinksNotKept(ILogger<T> logger, string kind, string name);

    /// <summary>A member being deleted had its placement taken away, in the unit of work that deletes it (FDW-8470).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="kind">What the member was placed as.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11711, Level = LogLevel.Information,
        Message = "Unplaced {typeName} '{name}' as a {kind}")]
    public static partial IGenericMessage MemberUnplaced(ILogger<T> logger, string typeName, string name, string kind);

    /// <summary>A newly made member was placed, in the same unit of work that made it (FDW-3692).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="kind">What the member was placed as.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11710, Level = LogLevel.Information,
        Message = "Placed {typeName} '{name}' as a {kind}")]
    public static partial IGenericMessage MemberPlaced(ILogger<T> logger, string typeName, string name, string kind);

    /// <summary>A newly made member was placed in the place its write stated, in the same unit of work that made it (FDW-9475).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeName">The domain's implementation contract.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="kind">What the member was placed as.</param>
    /// <param name="place">The place the write stated.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11713, Level = LogLevel.Information,
        Message = "Placed {typeName} '{name}' as a {kind} in '{place}', the place its write stated")]
    public static partial IGenericMessage MemberPlacedAsStated(ILogger<T> logger, string typeName, string name, string kind, string place);

    /// <summary>A member's write states a place, and the member states an owner of its own besides, so it is not made (FDW-9475).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the member is.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="place">The place the write stated.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21712, Level = LogLevel.Warning,
        Message = "{kind} '{name}' was not made: its write states the owning workspace '{place}' and the {kind} states an owner of its own besides; state one",
        ClientMessage = "{name} was not made: it states an owner and an owning workspace; state one of them.")]
    public static partial IGenericMessage PlacementStatedTwice(ILogger<T> logger, string kind, string name, string place);

    /// <summary>A member was not made: its write states a place, and the write reached the unit without the place having been read before the unit opened.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind">The placement kind the member is placed as.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="place">The place the write stated.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91714, Level = LogLevel.Error,
        Message = "{kind} '{name}' was not made: its write states the workspace '{place}', which is read before the unit of work opens, and this write reached a unit its caller opened without that read; the place is never read inside a unit (FDW-9475)",
        ClientMessage = "{name} was not made: this server cannot place it in a stated workspace on this route.")]
    public static partial IGenericMessage StatedPlaceNotResolved(ILogger<T> logger, string kind, string name, string place);

    /// <summary>A domain row and its implementation were deleted.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation contract this provider composes.</param>
    /// <param name="id">The domain row's logical id.</param>
    [MessageLogging(EventId = 11018, Level = LogLevel.Information,
        Message = "Deleted {typeName} {id}")]
    public static partial IGenericMessage DomainRowDeleted(ILogger<T> logger, string typeName, Guid id);

    // ── ImplementationProviderBase read/write (11019-11023) ──
    // Same gap, one layer down: Get/Save/Delete here had no logging on the successful path either.
    // This is the layer that actually reads the typed body (MsSqlConnection, RoleImplementation,
    // etc.) and composes its child collections.

    /// <summary>No typed implementation row exists for a domain id.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type being read.</param>
    /// <param name="domainId">The owning domain row's id.</param>
    [MessageLogging(EventId = 11019, Level = LogLevel.Trace,
        Message = "No {typeName} implementation row found for domain id {domainId}")]
    public static partial IGenericMessage ImplementationNotFound(ILogger<T> logger, string typeName, Guid domainId);

    /// <summary>A typed implementation row was found and composed.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type read.</param>
    /// <param name="domainId">The owning domain row's id.</param>
    [MessageLogging(EventId = 11020, Level = LogLevel.Trace,
        Message = "Composed {typeName} for domain id {domainId}")]
    public static partial IGenericMessage ImplementationComposed(ILogger<T> logger, string typeName, Guid domainId);

    /// <summary>A bulk read composed every current, non-deleted implementation row.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type read.</param>
    /// <param name="count">How many composed.</param>
    [MessageLogging(EventId = 11021, Level = LogLevel.Trace,
        Message = "Composed {count} {typeName} row(s)")]
    public static partial IGenericMessage ImplementationListComposed(ILogger<T> logger, string typeName, int count);

    /// <summary>A typed implementation row and its child collections were written.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type saved.</param>
    /// <param name="id">The row's id.</param>
    [MessageLogging(EventId = 11022, Level = LogLevel.Information,
        Message = "Saved {typeName} {id}")]
    public static partial IGenericMessage ImplementationSaved(ILogger<T> logger, string typeName, Guid id);

    /// <summary>A typed implementation row and its child collections were deleted.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type deleted.</param>
    /// <param name="domainId">The owning domain row's id.</param>
    [MessageLogging(EventId = 11023, Level = LogLevel.Information,
        Message = "Deleted {typeName} for domain id {domainId}")]
    public static partial IGenericMessage ImplementationDeleted(ILogger<T> logger, string typeName, Guid domainId);

    /// <summary>
    /// Logs that the gateway is being resolved for a configuration type via the lazy data gateway.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name the gateway is being resolved for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11002, Level = LogLevel.Trace,
        Message = "Gateway resolving for {typeName} via IDataGatewayProvider")]
    public static partial IGenericMessage GatewayResolving(ILogger<T> logger, string typeName);

    // ── Debug (9363) ──

    /// <summary>
    /// Logs the system and user counts being returned by a get-all operation for a configuration type.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="systemCount">The number of system-scope configurations being returned.</param>
    /// <param name="userCount">The number of user-scope configurations being returned.</param>
    /// <param name="typeName">The configuration type name being returned.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11003, Level = LogLevel.Debug,
        Message = "GetAll returning {systemCount} system + {userCount} user {typeName}")]
    public static partial IGenericMessage GetAllCounts(ILogger<T> logger, int systemCount, int userCount, string typeName);

    // ── Information (9364) ──

    /// <summary>
    /// Logs that the system index was rebuilt for a configuration type, reporting the entry count.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name whose system index was rebuilt.</param>
    /// <param name="count">The number of entries in the rebuilt system index.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11004, Level = LogLevel.Information,
        Message = "System index rebuilt for {typeName}: {count} entries")]
    public static partial IGenericMessage SystemIndexRebuilt(ILogger<T> logger, string typeName, int count);

    // ── Warning (9365-9367) ──

    /// <summary>
    /// Logs that a name collision occurred for a configuration type and that the system entry takes precedence.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name that collided.</param>
    /// <param name="name">The colliding configuration name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning,
        Message = "Name collision for {typeName} '{name}' -- system takes precedence")]
    public static partial IGenericMessage NameCollision(ILogger<T> logger, string typeName, string name);

    /// <summary>
    /// Logs that the gateway is unavailable for a configuration type and that only system-scope configuration is returned.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name the gateway was unavailable for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71000, Level = LogLevel.Warning,
        Message = "Gateway unavailable for {typeName} -- returning system-only config")]
    public static partial IGenericMessage GatewayUnavailable(ILogger<T> logger, string typeName);

    // ── Error (9368-9372) ──

    /// <summary>
    /// Logs that a data gateway query for a configuration type by name failed.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name being queried.</param>
    /// <param name="name">The name of the configuration being queried.</param>
    /// <param name="error">The error message describing the query failure.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71001, Level = LogLevel.Error,
        Message = "DataGateway query failed for {typeName} '{name}': {error}")]
    public static partial IGenericMessage QueryByNameFailed(ILogger<T> logger, string typeName, string name, string error);

    /// <summary>
    /// Logs that a data gateway get-all query for a configuration type failed.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name being queried.</param>
    /// <param name="error">The error message describing the query failure.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71002, Level = LogLevel.Error,
        Message = "DataGateway query failed for {typeName} GetAll: {error}")]
    public static partial IGenericMessage QueryAllFailed(ILogger<T> logger, string typeName, string error);

    /// <summary>
    /// Logs that a data gateway query for a configuration type by identifier failed.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name being queried.</param>
    /// <param name="id">The identifier of the configuration being queried.</param>
    /// <param name="error">The error message describing the query failure.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71003, Level = LogLevel.Error,
        Message = "DataGateway query failed for {typeName} by ID '{id}': {error}")]
    public static partial IGenericMessage QueryByIdFailed(ILogger<T> logger, string typeName, string id, string error);

    /// <summary>
    /// Logs that resolving the lazy data gateway for a configuration type failed.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name the gateway resolution failed for.</param>
    /// <param name="error">The error message describing the resolution failure.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61000, Level = LogLevel.Error,
        Message = "Data gateway could not be supplied for {typeName}: {error}")]
    public static partial IGenericMessage GatewayResolutionFailed(ILogger<T> logger, string typeName, string error);

    /// <summary>
    /// Logs an unexpected error that occurred in a specific method of a configuration type.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name where the error occurred.</param>
    /// <param name="methodName">The name of the method where the error occurred.</param>
    /// <param name="error">The error message describing the unexpected failure.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error,
        Message = "Unexpected error in {typeName}.{methodName}: {error}")]
    public static partial IGenericMessage UnexpectedError(ILogger<T> logger, string typeName, string methodName, string error);

    // ── Warning (9373) ──

    /// <summary>
    /// Logs that cache invalidation failed for a tag in a configuration type even though the write succeeded.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="tag">The cache tag that failed to be invalidated.</param>
    /// <param name="typeName">The configuration type name whose cache invalidation failed.</param>
    /// <param name="error">The error message describing the invalidation failure.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91001, Level = LogLevel.Warning,
        Message = "Cache invalidation failed for tag '{tag}' in {typeName} (write succeeded): {error}")]
    public static partial IGenericMessage CacheInvalidationFailed(ILogger<T> logger, string tag, string typeName, string error);

    // ── Warning (9374-9375) ── IDataStore tree key resolution

    /// <summary>
    /// Logs that a container was not found in a data store for a configuration type. The caller fails; nothing is
    /// read in its place.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being resolved.</param>
    /// <param name="containerName">The name of the container that was not found.</param>
    /// <param name="dataStoreName">The name of the data store the container was expected in.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61096, Level = LogLevel.Warning,
        Message = "Container '{containerName}' not found in store '{dataStoreName}' for {configTypeName}")]
    public static partial IGenericMessage ContainerNotFoundInStore(ILogger<T> logger, string configTypeName, string containerName, string dataStoreName);

    /// <summary>
    /// Logs that no suitable key was found for a container. The caller fails; nothing is read in its place.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being resolved.</param>
    /// <param name="containerName">The name of the container that has no suitable key.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61097, Level = LogLevel.Warning,
        Message = "No suitable key found for container '{containerName}' in {configTypeName}")]
    public static partial IGenericMessage NoSuitableKeyForContainer(ILogger<T> logger, string configTypeName, string containerName);

    /// <summary>
    /// Logged when an owner row carries no value under its container's declared Logical key, so its
    /// children cannot be loaded.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being loaded.</param>
    /// <param name="containerName">The owner's container.</param>
    /// <param name="logicalKey">The Logical key column the container declares.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61098, Level = LogLevel.Warning,
        Message = "Owner '{configTypeName}' in container '{containerName}' has no '{logicalKey}' value — its children were not loaded")]
    public static partial IGenericMessage OwnerLogicalKeyMissing(ILogger<T> logger, string configTypeName, string containerName, string logicalKey);

    /// <summary>
    /// Logged when an owner row's declared Logical key is present but empty, which cannot address
    /// any child rows.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being loaded.</param>
    /// <param name="containerName">The owner's container.</param>
    /// <param name="logicalKey">The Logical key column the container declares.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21791, Level = LogLevel.Warning,
        Message = "Owner '{configTypeName}' in container '{containerName}' has an empty '{logicalKey}' — its children were not loaded")]
    public static partial IGenericMessage OwnerLogicalKeyEmpty(ILogger<T> logger, string configTypeName, string containerName, string logicalKey);

    /// <summary>
    /// Logged when the gateway carries no data store by the provider's name, so no container in it can
    /// be looked up.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="containerName">The container whose keys were being looked up.</param>
    /// <param name="dataStoreName">The data store the provider reads from.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61099, Level = LogLevel.Warning,
        Message = "No data store '{dataStoreName}' on the gateway -- cannot look up keys for container '{containerName}'")]
    public static partial IGenericMessage DataStoreNotFound(ILogger<T> logger, string containerName, string dataStoreName);

    /// <summary>
    /// Logged when a data store answers a path lookup successfully but with nothing in it.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="containerName">The container whose keys were being looked up.</param>
    /// <param name="pathName">The path the container was expected under.</param>
    /// <param name="dataStoreName">The data store the path was looked up in.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61100, Level = LogLevel.Warning,
        Message = "Path '{pathName}' not found in store '{dataStoreName}' -- cannot look up keys for container '{containerName}'")]
    public static partial IGenericMessage PathNotFound(ILogger<T> logger, string containerName, string pathName, string dataStoreName);

    /// <summary>
    /// Logged when a container is found but declares no key of the type a lookup needs. Names the key
    /// type, so a missing Physical key and a missing Logical key read differently.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="containerName">The container that declares no such key.</param>
    /// <param name="keyTypeName">The key type that was not declared -- Physical or Logical.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61101, Level = LogLevel.Warning,
        Message = "Container '{containerName}' declares no {keyTypeName} key")]
    public static partial IGenericMessage ContainerKeyNotDeclared(ILogger<T> logger, string containerName, string keyTypeName);

    // ── Error (9376) ──

    /// <summary>
    /// Logs that building the filter expression for a container in a configuration type failed.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being resolved.</param>
    /// <param name="containerName">The name of the container whose filter expression build failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91002, Level = LogLevel.Error,
        Message = "Filter expression build failed for container '{containerName}' in {configTypeName}")]
    public static partial IGenericMessage FilterExpressionBuildFailed(ILogger<T> logger, string configTypeName, string containerName);

    // ── Trace (9377-9378) — child-only container name resolution via parent ──

    /// <summary>
    /// Logs that a child-only container lookup is resolving its parent container by name before fetching the child.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being resolved.</param>
    /// <param name="containerName">The name of the child-only container being resolved.</param>
    /// <param name="parentContainerName">The name of the parent container being resolved.</param>
    /// <param name="name">The name used to resolve the parent container.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11005, Level = LogLevel.Trace,
        Message = "Child-only container '{containerName}' — resolving parent '{parentContainerName}' by name '{name}' for {configTypeName}")]
    public static partial IGenericMessage ChildOnlyResolvingParent(ILogger<T> logger, string configTypeName, string containerName, string parentContainerName, string name);

    /// <summary>
    /// Logs that a parent container was resolved to an identifier and that the child container is being fetched by foreign key.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being resolved.</param>
    /// <param name="containerName">The name of the child container being fetched.</param>
    /// <param name="parentContainerName">The name of the resolved parent container.</param>
    /// <param name="domainConfigurationId">The resolved identifier of the parent container.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11006, Level = LogLevel.Trace,
        Message = "Parent '{parentContainerName}' resolved id='{domainConfigurationId}' — fetching child '{containerName}' by FK for {configTypeName}")]
    public static partial IGenericMessage ChildOnlyParentResolved(ILogger<T> logger, string configTypeName, string containerName, string parentContainerName, string domainConfigurationId);

    // ── Error (9379) — explicit key overload ──

    /// <summary>
    /// Logs that a name-based get was called on a container that has no natural key and incomplete foreign-key metadata, so an identifier-based or explicit-key lookup must be used instead.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="configTypeName">The configuration type name being resolved.</param>
    /// <param name="containerName">The name of the container that has no natural key.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31002, Level = LogLevel.Error,
        Message = "Get(string name) called on container '{containerName}' for {configTypeName} but no Natural key is defined and FK metadata is incomplete — use Get(Guid id) or Get(IContainerKey, value)")]
    public static partial IGenericMessage NoNaturalKeyForContainer(ILogger<T> logger, string configTypeName, string containerName);

    // ── Error (9350) — missing ConfigurationCommand for non-empty child ──

    /// <summary>
    /// Logs that a cascade child save found no configuration command registered for a child type on a parent type, so a type option must be added or the child removed from the parent's collection property.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="parentTypeName">The parent configuration type name being saved.</param>
    /// <param name="childTypeName">The child configuration type name that has no registered command.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61001, Level = LogLevel.Error,
        Message = "CascadeChildSave: no ConfigurationCommand registered for child type '{childTypeName}' on parent '{parentTypeName}' — add a [TypeOption] for this child or remove it from the parent's IEnumerable property")]
    public static partial IGenericMessage NoChildCommandForType(ILogger<T> logger, string parentTypeName, string childTypeName);

    /// <summary>
    /// Logs that a cascade skipped a child collection item because it does not implement IGenericConfiguration, so the row was never written and no error was raised.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="parentTypeName">The parent configuration type name being saved.</param>
    /// <param name="childTypeName">The child type that was skipped.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61002, Level = LogLevel.Error,
        Message = "CascadeChildSave: skipped '{childTypeName}' on parent '{parentTypeName}' because it does not implement IGenericConfiguration — the row was NOT written and nothing else will report this; add the interface to the child configuration")]
    public static partial IGenericMessage ChildSkippedNotConfiguration(ILogger<T> logger, string parentTypeName, string childTypeName);

    // ── Typed-body composition (9380-9385) — the read mirror of the typed-body save ──

    /// <summary>
    /// Logs that a typed-body configuration provider was registered for a discriminator on a header type.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The header configuration type name the typed provider was registered on.</param>
    /// <param name="implementation">The discriminator the typed provider was registered for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11007, Level = LogLevel.Trace,
        Message = "Registered typed-body provider for {typeName} discriminator '{implementation}'")]
    public static partial IGenericMessage TypedProviderRegistered(ILogger<T> logger, string typeName, string implementation);

    /// <summary>
    /// Logs that the typed body is being loaded for a header using its discriminator.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The header configuration type name whose typed body is being loaded.</param>
    /// <param name="name">The name of the header whose typed body is being loaded.</param>
    /// <param name="implementation">The discriminator used to load the typed body.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11008, Level = LogLevel.Trace,
        Message = "Loading typed body for {typeName} '{name}' using discriminator '{implementation}'")]
    public static partial IGenericMessage LoadingTypedBody(ILogger<T> logger, string typeName, string name, string implementation);

    /// <summary>
    /// Logs that the typed body was successfully loaded and attached to a header.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The header configuration type name whose typed body was loaded.</param>
    /// <param name="name">The name of the header whose typed body was loaded.</param>
    /// <param name="implementation">The discriminator used to load the typed body.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11009, Level = LogLevel.Trace,
        Message = "Typed body loaded for {typeName} '{name}' (discriminator '{implementation}')")]
    public static partial IGenericMessage TypedBodyLoaded(ILogger<T> logger, string typeName, string name, string implementation);

    /// <summary>
    /// Logs that a header carries no discriminator, so its typed body cannot be composed.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The header configuration type name missing a discriminator.</param>
    /// <param name="name">The name of the header missing a discriminator.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11010, Level = LogLevel.Debug,
        Message = "Header {typeName} '{name}' has no Implementation — typed body not composed")]
    public static partial IGenericMessage NoImplementationForTypedBody(ILogger<T> logger, string typeName, string name);

    /// <summary>Logs that no implementation configuration provider is registered for a Implementation.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The configuration's name.</param>
    /// <param name="implementation">The Implementation the record names.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61006, Level = LogLevel.Error,
        Message = "No implementation configuration provider registered for Implementation '{implementation}' — cannot compose '{name}'")]
    public static partial IGenericMessage NoImplementationProvider(ILogger<T> logger, string name, string implementation);

    /// <summary>
    /// Logged when a provider offered for registration cannot be erased to the interface the
    /// registry stores.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The name the provider was being registered under.</param>
    /// <param name="providerType">The type that was offered.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    /// <remarks>
    /// Distinct from <see cref="NoImplementationProvider"/> because nothing was looked up: this is a
    /// failed cast at registration time, and the Implementation may be registered perfectly well.
    /// Sharing one message sent readers to check a registry that was not the problem.
    /// </remarks>
    [MessageLogging(EventId = 61007, Level = LogLevel.Error,
        Message = "Provider offered for '{name}' is not an IServiceConfigurationProvider — it is '{providerType}', so it cannot be registered")]
    public static partial IGenericMessage ProviderNotErasable(ILogger<T> logger, string name, string providerType);

    /// <summary>
    /// Logged when a composed domain record carries no Implementation to dispatch on.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="identifier">The name or id the record was read for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    /// <remarks>
    /// Also distinct: nothing was looked up here either, because there was nothing to look up with.
    /// The row itself is incomplete, which is a data problem rather than a registration one.
    /// </remarks>
    [MessageLogging(EventId = 61008, Level = LogLevel.Error,
        Message = "Domain record '{identifier}' carries no Implementation, so no implementation provider can be chosen for it")]
    public static partial IGenericMessage RecordHasNoImplementation(ILogger<T> logger, string identifier);

    /// <summary>
    /// Logged when a domain record names a registered implementation but carries none.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="identifier">The record's name.</param>
    /// <param name="implementation">The implementation the record names.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    /// <remarks>
    /// The write half of the same fault <see cref="NoImplementationProvider"/> names on read. A row
    /// that names an implementation and carries none is the bodiless domain record that cannot be
    /// composed later, so it is refused here rather than written and failed at boot.
    /// </remarks>
    [MessageLogging(EventId = 61010, Level = LogLevel.Error,
        Message = "Domain record '{identifier}' names implementation '{implementation}' but carries no implementation configuration, so it would be saved as a record nothing can compose")]
    public static partial IGenericMessage IncompleteAggregate(ILogger<T> logger, string identifier, string implementation);

    /// <summary>
    /// Logs that no POCO mapper was found for a header type, so the loaded typed body was left unattached.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The header configuration type name with no registered mapper.</param>
    /// <param name="name">The name of the header whose typed body was left unattached.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11011, Level = LogLevel.Debug,
        Message = "No PocoMapper for {typeName} '{name}' — typed body loaded but not attached")]
    public static partial IGenericMessage NoMapperForTypedBody(ILogger<T> logger, string typeName, string name);

    /// <summary>
    /// Logs that no typed-body provider is registered for a header's discriminator.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The header configuration type name being composed.</param>
    /// <param name="implementation">The discriminator for which no typed provider was found.</param>
    /// <param name="name">The name of the header that could not be composed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61087, Level = LogLevel.Error,
        Message = "No typed-body provider registered for {typeName} discriminator '{implementation}' (header '{name}')")]
    public static partial IGenericMessage NoTypedProviderForImplementation(ILogger<T> logger, string typeName, string implementation, string name);

    /// <summary>
    /// Logs that the configuration record a caller asked to act on does not exist.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The configuration type being resolved.</param>
    /// <param name="identifier">The name or Id that resolved to nothing.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 30000, Level = LogLevel.Error,
        Message = "{typeName} '{identifier}' was not found")]
    public static partial IGenericMessage ConfigurationNotFound(ILogger<T> logger, string typeName, string identifier);

    /// <summary>
    /// Logs that a polymorphic header was saved without the typed body its discriminator requires.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="typeName">The header configuration type being saved.</param>
    /// <param name="name">The name of the record being saved.</param>
    /// <param name="implementation">The discriminator whose typed provider is registered.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 20000, Level = LogLevel.Error,
        Message = "{typeName} '{name}' declares '{implementation}' but carries no typed body; the aggregate is incomplete and cannot be saved")]
    public static partial IGenericMessage TypedBodyMissingOnSave(ILogger<T> logger, string typeName, string name, string implementation);

    /// <summary>
    /// Logs that loading the typed body failed for a header.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="exception">The exception that caused the typed body load to fail.</param>
    /// <param name="typeName">The header configuration type name whose typed body failed to load.</param>
    /// <param name="name">The name of the header whose typed body failed to load.</param>
    /// <param name="implementation">The discriminator used when the load failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71004, Level = LogLevel.Error,
        Message = "Failed to load typed body for {typeName} '{name}' (discriminator '{implementation}')")]
    public static partial IGenericMessage TypedBodyLoadFailed(ILogger<T> logger, Exception exception, string typeName, string name, string implementation);

    // ── Child composition (9387) — the read mirror of the child-collection save ──

    /// <summary>
    /// Logs that an inbound FK binding has no matching child descriptor on the owner mapper, so it is skipped.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="keyName">The FK key name of the skipped inbound binding.</param>
    /// <param name="childContainerName">The child container that declares the inbound FK.</param>
    /// <param name="ownerTypeName">The owner configuration type name being composed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11012, Level = LogLevel.Debug,
        Message = "Child composition: FK key '{keyName}' from child container '{childContainerName}' has no descriptor on {ownerTypeName} — skipped (typed-body or cross-cutting FK)")]
    public static partial IGenericMessage ChildBindingSkippedNoDescriptor(ILogger<T> logger, string keyName, string childContainerName, string ownerTypeName);

    // ── Trace (9389) — KVP property-collection child save (FDW-547) ──

    /// <summary>
    /// Logs that a property-collection (KVP) child bag was cascade-saved for an owner, reporting the
    /// entry count.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="ownerTypeName">The owner configuration type name whose KVP bag was saved.</param>
    /// <param name="childContainerName">The KVP child container the entries were saved to.</param>
    /// <param name="count">The number of key/value entries saved.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11013, Level = LogLevel.Trace,
        Message = "KVP child '{childContainerName}' saved {count} entries for owner {ownerTypeName}")]
    public static partial IGenericMessage KvpChildSaved(ILogger<T> logger, string ownerTypeName, string childContainerName, int count);

    // ── Error (9388) — implementation name lookup guard ──

    /// <summary>
    /// Logs that a name-based lookup was called on an implementation table that has a domain
    /// parent join and therefore no Name column. The caller must resolve by parent Id (Get(Guid)) instead.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration type name that cannot be resolved by name.</param>
    /// <param name="tableName">The table name that has no Name column.</param>
    /// <param name="name">The name value that was supplied to the failed lookup.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31003, Level = LogLevel.Error,
        Message = "Implementation table '{tableName}' (for {typeName}) cannot be resolved by name '{name}' — it has a domain parent join and no Name column; resolve by parent Id (Get(Guid)).")]
    public static partial IGenericMessage ImplementationNotResolvableByName(ILogger<T> logger, string typeName, string tableName, string name);

    /// <summary>
    /// Logs when a record handed to the type-erased Save is not this provider's configuration type.
    /// </summary>
    [MessageLogging(EventId = 21714, Level = LogLevel.Error, Message = "Cannot save '{actualType}': this provider handles '{expectedType}'")]
    public static partial IGenericMessage UntypedSaveTypeMismatch(ILogger<T> logger, string expectedType, string actualType);

    /// <summary>
    /// Logged when abandoning a half-written configuration record fails. The write's own failure is
    /// what the caller returns, so this is recorded rather than returned -- reporting the cleanup
    /// instead of the cause would hide why the save was abandoned in the first place.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="reason">Why the rollback did not complete.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91004, Level = LogLevel.Error,
        Message = "Rolling back a partly written configuration record failed: {reason}")]
    public static partial IGenericMessage WriteScopeRollbackFailed(ILogger<T> logger, string reason);

    /// <summary>
    /// Logged when a command that is not a query is sent through a write scope's Read (FDW-4782). Read records nothing for
    /// invalidation, so a write run through it would leave every cached read of its container stale; it is refused instead.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="commandType">The command's type.</param>
    /// <param name="container">The container it targets.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91101, Level = LogLevel.Error,
        Message = "A {commandType} command on '{container}' was sent through a configuration write scope's Read, which runs queries only; a write goes through the scope's write path so its cached reads are dropped after the commit")]
    public static partial IGenericMessage WriteScopeReadNotAQuery(ILogger<T> logger, string commandType, string container);

    /// <summary>
    /// Logged when a registered implementation provider cannot write inside the domain's unit of
    /// work. Reading one does not require it, so the demand is made here rather than at registration.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="name">The record being written.</param>
    /// <param name="providerType">The provider that cannot take part.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61092, Level = LogLevel.Error,
        Message = "Implementation provider '{providerType}' cannot write '{name}' inside the record's unit of work")]
    public static partial IGenericMessage ProviderCannotJoinWrite(ILogger<T> logger, string name, string providerType);


    /// <summary>Reports a missing mapper when detaching cached configuration rows.</summary>
    [MessageLogging(EventId = 61013, Level = LogLevel.Error,
        Message = "Cannot detach cached configuration '{configurationType}': no POCO mapper is registered")]
    public static partial IGenericMessage DetachMapperMissing(ILogger<T> logger, string configurationType);

    /// <summary>Reports a child collection that cannot be composed because its row type has no mapper.</summary>
    [MessageLogging(EventId = 61026, Level = LogLevel.Error,
        Message = "Cannot load the '{childType}' children of '{ownerType}': no POCO mapper is registered for the child type")]
    public static partial IGenericMessage ChildMapperMissing(ILogger<T> logger, string childType, string ownerType);

    /// <summary>Reports a narrowing on a collection the narrowed rows do not hold (FDW-9984).</summary>
    [MessageLogging(EventId = 61091, Level = LogLevel.Error,
        Message = "Cannot narrow the '{childType}' rows by the '{heldType}' rows they hold: '{childType}' has no collection of that type")]
    public static partial IGenericMessage NarrowingHeldTypeNotHeld(ILogger<T> logger, string childType, string heldType);

    /// <summary>Reports that the version of a stored row cannot be stated, so it is not changed (FDW-8366).</summary>
    [MessageLogging(EventId = 61034, Level = LogLevel.Error,
        Message = "The current row of '{containerName}' was read without a value for its Physical key field '{field}', so its version is not known and it is not changed")]
    public static partial IGenericMessage VersionValueMissing(ILogger<T> logger, string containerName, string field);

    /// <summary>Reports a record that cannot be reread inside a unit because it holds child collections (FDW-8366).</summary>
    [MessageLogging(EventId = 61035, Level = LogLevel.Error,
        Message = "{typeName} holds child collections, which are not read inside a unit of work, so its stored record cannot be reread there")]
    public static partial IGenericMessage StoredReadNeedsNoCollections(ILogger<T> logger, string typeName);

    /// <summary>Reports a domain whose stored member cannot be reread and changed in one unit (FDW-8366).</summary>
    [MessageLogging(EventId = 61036, Level = LogLevel.Error,
        Message = "A stored {typeName} cannot be reread inside a unit of work: its provider cannot state versions, or it fills or prepares its records from other stores, which such a read does not do")]
    public static partial IGenericMessage StoredReadNotSupported(ILogger<T> logger, string typeName);

    /// <summary>Traces a read of a domain's deleted members (FDW-9987).</summary>
    [MessageLogging(EventId = 11059, Level = LogLevel.Trace, Message = "Read {count} deleted {typeName} member(s)")]
    public static partial IGenericMessage DeletedMembersRead(ILogger<T> logger, string typeName, int count);

    /// <summary>Records that a deleted member was brought back (FDW-9987).</summary>
    [MessageLogging(EventId = 11060, Level = LogLevel.Information, Message = "Restored {typeName} '{name}' ({id})",
        TypeCode = new[] { 'D', 'E', 'F', 'A', 'U', 'L', 'T', 'P', 'R', 'O', 'V', 'I', 'D', 'E', 'R' })]
    public static partial IGenericMessage MemberRestored(ILogger<T> logger, string typeName, string name, Guid id);

    /// <summary>Reports a restore of a member that is not deleted, or that never was one (FDW-9987).</summary>
    [MessageLogging(EventId = 31063, Level = LogLevel.Warning,
        Message = "No deleted {typeName} '{key}' was found, so there is nothing to restore",
        ClientMessage = "No deleted {typeName} '{key}' was found, so there is nothing to restore")]
    public static partial IGenericMessage RestoreTargetNotFound(ILogger<T> logger, string typeName, string key);

    /// <summary>Reports a deleted domain row whose implementation row was not deleted with it (FDW-9987).</summary>
    [MessageLogging(EventId = 61037, Level = LogLevel.Error,
        Message = "The deleted {typeName} '{name}' ({id}) has no deleted implementation row, so its record cannot be read")]
    public static partial IGenericMessage DeletedRecordMissing(ILogger<T> logger, string typeName, string name, Guid id);

    /// <summary>Reports a write that cannot cascade to an owner's children because the owner type has no mapper.</summary>
    [MessageLogging(EventId = 61033, Level = LogLevel.Error,
        Message = "Cannot {operation} the children of '{ownerType}': no POCO mapper is registered for it, so its child collections are unknown and nothing is written")]
    public static partial IGenericMessage CascadeMapperMissing(ILogger<T> logger, string ownerType, string operation);

    /// <summary>
    /// Reports a child query the gateway answered as a success with no result set -- a contract
    /// breach, since an empty collection is an empty list, not an absent one.
    /// </summary>
    [MessageLogging(EventId = 91106, Level = LogLevel.Error,
        Message = "Child query on '{childContainer}' for owner {ownerId} succeeded but returned no result set")]
    public static partial IGenericMessage ChildQueryReturnedNoResult(ILogger<T> logger, string childContainer, string ownerId);

    /// <summary>
    /// Reports a configuration record refused because one of its child collections could not be
    /// loaded. The record fails rather than loading without them: a record missing part of itself
    /// looks complete to every caller, which is how AuthDb once loaded with zero paths. It is a log line only: the
    /// caller is answered the child's own failure, so one that can be retried still can (FDW-10131).
    /// </summary>
    [MessageLogging(EventId = 61028, Level = LogLevel.Error,
        Message = "Configuration '{configurationType}' refused: its children could not be loaded ({reason})")]
    public static partial IGenericMessage AggregateChildrenUnloaded(ILogger<T> logger, string configurationType, string? reason);

    /// <summary>Identifies the owner and physical join used to load child configuration.</summary>
    // Why Debug: one of these fires per child collection per aggregate load, so a single page of
    // configuration emits dozens. That is mechanism detail for someone tracing a read, not a record
    // of anything the system did on its own behalf, which is what the Information tier is for.
    [MessageLogging(EventId = 11040, Level = LogLevel.Debug,
        Message = "Configuration child read: store='{store}', path='{path}', child='{child}', owner='{owner}', ownerId={ownerId}, foreignKey='{foreignKey}'")]
    public static partial IGenericMessage ChildReadStarting(ILogger<T> logger, string store, string path, string child, string owner, string ownerId, string foreignKey);

    /// <summary>Reports the number of composed child configuration rows.</summary>
    // Why Debug: the counterpart to 11040 and just as frequent. The row count earns its place when
    // someone is diagnosing an aggregate that loaded short, and nowhere else.
    [MessageLogging(EventId = 11041, Level = LogLevel.Debug,
        Message = "Configuration child read completed: child='{child}', ownerId={ownerId}, rows={count}")]
    public static partial IGenericMessage ChildReadCompleted(ILogger<T> logger, string child, string ownerId, int count);

    /// <summary>Reports the join an implementation's rows reach their domain by.</summary>
    [MessageLogging(EventId = 11050, Level = LogLevel.Debug,
        Message = "Implementation '{configType}' in '{container}' reaches domain '{domain}' by column '{foreignKey}' to '{joinColumn}', filtered on '{keyColumn}'")]
    public static partial IGenericMessage DomainJoinResolved(ILogger<T> logger, string configType, string container, string foreignKey, string domain, string joinColumn, string keyColumn);

    /// <summary>Traces an implementation row's children being loaded through its domain.</summary>
    [MessageLogging(EventId = 11051, Level = LogLevel.Trace,
        Message = "Loading the children of implementation '{configType}' in '{container}' through domain '{domain}', domainId={domainId}")]
    public static partial IGenericMessage ImplementationChildrenThroughDomain(ILogger<T> logger, string configType, string container, string domain, Guid domainId);

    /// <summary>Traces a child row being written with the Foreign key values its owner's write returned.</summary>
    [MessageLogging(EventId = 11053, Level = LogLevel.Trace,
        Message = "Writing '{childType}' into '{childContainer}' under '{ownerContainer}' with [{foreignKeyValues}]")]
    public static partial IGenericMessage ChildWritten(ILogger<T> logger, string childType, string childContainer, string ownerContainer, string foreignKeyValues);

    /// <summary>Traces the rows of a container retired under one retired owner row.</summary>
    [MessageLogging(EventId = 11054, Level = LogLevel.Trace,
        Message = "Retired {count} row(s) of '{childContainer}' under '{ownerContainer}' matching [{foreignKeyValues}] (markDeleted={markDeleted})")]
    public static partial IGenericMessage ChildrenRetired(ILogger<T> logger, string childContainer, string ownerContainer, string foreignKeyValues, int count, bool markDeleted);

    /// <summary>Traces the Foreign key a child's values are filled through.</summary>
    [MessageLogging(EventId = 11055, Level = LogLevel.Trace,
        Message = "Foreign key '{keyName}' on '{childContainer}' filled from '{parentContainer}': [{fieldMap}]")]
    public static partial IGenericMessage ForeignKeyFilled(ILogger<T> logger, string keyName, string childContainer, string parentContainer, string fieldMap);

    /// <summary>Traces an implementation row written or retired under its domain row.</summary>
    [MessageLogging(EventId = 11056, Level = LogLevel.Trace,
        Message = "Implementation '{configType}' in '{container}' {operation} under domain '{domainContainer}': {retiredCount} version(s) retired")]
    public static partial IGenericMessage ImplementationUnderDomain(ILogger<T> logger, string configType, string container, string operation, string domainContainer, int retiredCount);

    /// <summary>Traces the domain row a save or delete hangs its implementation from.</summary>
    [MessageLogging(EventId = 11057, Level = LogLevel.Debug,
        Message = "Domain row '{name}' in '{domainContainer}' {state}; key values [{keyValues}]")]
    public static partial IGenericMessage DomainRowResolved(ILogger<T> logger, string name, string domainContainer, string state, string keyValues);

    /// <summary>Logged when a child container declares no Foreign key to the container its owner lives in.</summary>
    [MessageLogging(EventId = 61015, Level = LogLevel.Error,
        Message = "Container '{childContainer}' declares no Foreign key to '{parentContainer}', so its rows cannot be written under it")]
    public static partial IGenericMessage NoForeignKeyToParent(ILogger<T> logger, string childContainer, string parentContainer);

    /// <summary>Logged when a child container declares more than one Foreign key to its owner's container.</summary>
    [MessageLogging(EventId = 61016, Level = LogLevel.Error,
        Message = "Container '{childContainer}' declares {count} Foreign keys to '{parentContainer}'; which one holds the owner is not configured")]
    public static partial IGenericMessage AmbiguousForeignKeyToParent(ILogger<T> logger, string childContainer, string parentContainer, int count);

    /// <summary>Logged when the owner's key values lack the field a child's Foreign key references.</summary>
    [MessageLogging(EventId = 61017, Level = LogLevel.Error,
        Message = "Foreign key '{keyName}' on '{childContainer}' references field '{field}' of '{parentContainer}', which the owner's write did not return")]
    public static partial IGenericMessage ReferencedValueMissing(ILogger<T> logger, string keyName, string childContainer, string parentContainer, string field);

    /// <summary>Logged when a save returns no key values for the row it inserted.</summary>
    [MessageLogging(EventId = 91107, Level = LogLevel.Error,
        Message = "Save into '{container}' returned no key values for the row it wrote, so nothing can be written under it")]
    public static partial IGenericMessage WriteReturnedNoRow(ILogger<T> logger, string container);

    /// <summary>Logged when a child's Foreign key to its owner has more than one field, which the child join cannot express.</summary>
    [MessageLogging(EventId = 61020, Level = LogLevel.Error,
        Message = "Foreign key '{keyName}' on '{childContainer}' to '{parentContainer}' has {fieldCount} fields; the child read joins on one")]
    public static partial IGenericMessage CompositeForeignKeyToParent(ILogger<T> logger, string keyName, string childContainer, string parentContainer, int fieldCount);

    /// <summary>Logged when a name/value child collection reaches the provider without the table its attribute declares.</summary>
    [MessageLogging(EventId = 61021, Level = LogLevel.Error,
        Message = "'{ownerType}.{property}' is a name/value child collection with no [ConfigurationChildTable]; its rows cannot be read or written")]
    public static partial IGenericMessage ChildTableNotDeclared(ILogger<T> logger, string ownerType, string property);

    /// <summary>Traces the domain container an implementation provider was attached to at registration.</summary>
    [MessageLogging(EventId = 11058, Level = LogLevel.Trace,
        Message = "Implementation '{configType}' in '{container}' attached to domain container '{domainContainer}'")]
    public static partial IGenericMessage DomainAttached(ILogger<T> logger, string configType, string container, string domainContainer);

    /// <summary>Logged when an implementation provider is read before any domain provider registered it.</summary>
    [MessageLogging(EventId = 61022, Level = LogLevel.Error,
        Message = "Implementation '{configType}' in '{container}' has no domain container: no domain provider registered it")]
    public static partial IGenericMessage DomainNotAttached(ILogger<T> logger, string configType, string container);

    /// <summary>Logged when a data store declares one container name in more than one of its paths and the container is looked up by that name alone.</summary>
    [MessageLogging(EventId = 61025, Level = LogLevel.Error,
        Message = "Container '{container}' is declared {count} times in data store '{store}', in the paths [{paths}]; a container looked up by its name alone must be declared once")]
    public static partial IGenericMessage ContainerDeclaredMoreThanOnce(ILogger<T> logger, string container, string store, int count, string paths);

    /// <summary>Logged when an implementation provider is asked for by a name nothing registered.</summary>
    [MessageLogging(EventId = 61023, Level = LogLevel.Error,
        Message = "No '{configType}' implementation provider is registered under '{implementation}'")]
    public static partial IGenericMessage ImplementationNotRegistered(ILogger<T> logger, string configType, string implementation);

    /// <summary>Logged when a container a child hangs from declares no Physical key for the child's owner key to reference.</summary>
    [MessageLogging(EventId = 61024, Level = LogLevel.Error,
        Message = "Container '{parent}' declares no Physical key, so no key from '{child}' can hold its rows")]
    public static partial IGenericMessage PhysicalKeyNotDeclared(ILogger<T> logger, string parent, string child);

    /// <summary>Logged when a domain row read back for a save or delete carries no value for its Logical key.</summary>
    [MessageLogging(EventId = 61019, Level = LogLevel.Error,
        Message = "Domain row '{name}' in '{domainContainer}' carries no value for Logical key field '{field}'")]
    public static partial IGenericMessage DomainLogicalValueMissing(ILogger<T> logger, string name, string domainContainer, string field);

    /// <summary>
    /// Logged when an implementation row reaches the child load without the domain Id it was given,
    /// so its children cannot be filtered to it and none are loaded.
    /// </summary>
    [MessageLogging(EventId = 61014, Level = LogLevel.Error,
        Message = "Implementation '{configType}' in '{container}' carries no domain Id, so its children cannot be loaded")]
    public static partial IGenericMessage ImplementationOwnerIdMissing(ILogger<T> logger, string configType, string container);

    /// <summary>
    /// Reports a configuration read refused because a paging or depth argument is out of range. A
    /// page with no rows, a negative offset or a negative depth has no meaning to answer with.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration contract being read.</param>
    /// <param name="name">The argument that is out of range.</param>
    /// <param name="value">The value it was given.</param>
    [MessageLogging(EventId = 20003, Level = LogLevel.Error,
        Message = "{typeName} read refused: '{name}' is out of range ({value})")]
    public static partial IGenericMessage ReadArgumentOutOfRange(ILogger<T> logger, string typeName, string name, int value);

    /// <summary>
    /// Reports a child read refused because the owner type declares no collection of the child type
    /// asked for, so there is no table or key to read it through.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="ownerType">The owner type the children were asked of.</param>
    /// <param name="childType">The child type asked for.</param>
    [MessageLogging(EventId = 61029, Level = LogLevel.Error,
        Message = "'{ownerType}' declares no collection of '{childType}'")]
    public static partial IGenericMessage ChildCollectionNotOnOwner(ILogger<T> logger, string ownerType, string childType);

    /// <summary>
    /// Reports a page of domain rows that came back from the gateway as a success carrying no row set.
    /// An empty page is an empty set; no set at all is not an answer.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration contract being read.</param>
    /// <param name="skip">The page's offset.</param>
    /// <param name="take">The page's size.</param>
    [MessageLogging(EventId = 91108, Level = LogLevel.Error,
        Message = "The {typeName} page at {skip} (size {take}) returned no result")]
    public static partial IGenericMessage DomainPageReturnedNoResult(ILogger<T> logger, string typeName, int skip, int take);

    /// <summary>
    /// Reports a domain record that lists a field its implementation does not carry. A read has
    /// nowhere on the implementation to put the value, and a save has nothing to write it from.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domainType">The domain record that lists the field.</param>
    /// <param name="implementationType">The implementation that lacks it.</param>
    /// <param name="field">The field.</param>
    [MessageLogging(EventId = 60004, Level = LogLevel.Error,
        Message = "{domainType} lists '{field}', which {implementationType} does not carry")]
    public static partial IGenericMessage ListFieldNotOnImplementation(ILogger<T> logger, string domainType, string implementationType, string field);

    /// <summary>Reports a write of a member with no tenant, in a domain whose record holds its tenant (FDW-10677).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="implementationType">The member's type.</param>
    /// <param name="name">The member's name.</param>
    [MessageLogging(EventId = 60013, Level = LogLevel.Error,
        Message = "{implementationType} '{name}' has no tenant, so it was not written")]
    public static partial IGenericMessage TenantNotStated(ILogger<T> logger, string implementationType, string name);

    /// <summary>
    /// Logs a domain refusing an implementation whose child lists have no save command (FDW-8295, FDW-8308): a save of their parent, and a read of
    /// it with its children, would fail on each with SERVICES-61001.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain the implementation was to attach to.</param>
    /// <param name="implementation">The implementation name.</param>
    /// <param name="count">How many lists have no command.</param>
    /// <param name="lists">Each list, as its parent, the list and the child type that needs a ConfigurationCommands option.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60005, Level = LogLevel.Critical,
        Message = "{domain} refuses the implementation '{implementation}': {count} child lists have no ConfigurationCommands option: {lists}. A save of each parent, and a read of it with its children, would fail with SERVICES-61001",
        ClientMessage = "A domain refused an implementation whose child lists cannot be saved, so the host does not start")]
    public static partial IGenericMessage ChildCommandsMissing(ILogger<T> logger, string domain, string implementation, int count, string lists);

    /// <summary>
    /// Logs a domain refusing an implementation provider that states no configuration type (FDW-8314), so nothing about its save and read can be
    /// checked. A real implementation provider always states one; this is a stand-in that does not.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain the implementation was to attach to.</param>
    /// <param name="implementation">The implementation name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60006, Level = LogLevel.Critical,
        Message = "{domain} refuses the implementation '{implementation}': its provider states no configuration type, so its save and read cannot be checked",
        ClientMessage = "A domain refused an implementation that states no configuration type, so the host does not start")]
    public static partial IGenericMessage ConfigurationTypeNotStated(ILogger<T> logger, string domain, string implementation);

    /// <summary>
    /// Logs a domain refusing an implementation whose configuration type, or a type in one of its child lists, has no mapper (FDW-8314): the save
    /// cannot cascade it (CascadeMapperMissing) and the read cannot detach it (DetachMapperMissing).
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain the implementation was to attach to.</param>
    /// <param name="implementation">The implementation name.</param>
    /// <param name="types">Every walked type with no mapper.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60007, Level = LogLevel.Critical,
        Message = "{domain} refuses the implementation '{implementation}': these configuration types have no mapper, so they can neither be saved nor read: {types}",
        ClientMessage = "A domain refused an implementation whose configuration cannot be saved or read, so the host does not start")]
    public static partial IGenericMessage ConfigurationTypeNotMapped(ILogger<T> logger, string domain, string implementation, string types);

    /// <summary>
    /// Logs a domain refusing an implementation whose type has an init-only property that the domain's row lists (FDW-8590): a read copies the domain row's list fields
    /// onto the record, and a property that is init-only cannot be set that way.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain the implementation was to attach to.</param>
    /// <param name="implementation">The implementation name.</param>
    /// <param name="configurationType">The implementation's configuration type.</param>
    /// <param name="fields">The list fields that are init-only.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60011, Level = LogLevel.Critical,
        Message = "{domain} refuses the implementation '{implementation}': its type {configurationType} declares the list fields {fields} as init-only, so a read cannot set them from the domain row. Give them setters",
        ClientMessage = "A domain refused an implementation with init-only list fields, so the host does not start")]
    public static partial IGenericMessage ListFieldsInitOnly(ILogger<T> logger, string domain, string implementation, string configurationType, string fields);

    /// <summary>
    /// Logs a domain refusing an implementation because its domain record type has init-only properties (FDW-8590): a page of the domain copies every property of each
    /// row, and a save sets the list fields on a new row, so a property that is init-only is lost or left unset.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain the implementation was to attach to.</param>
    /// <param name="implementation">The implementation name.</param>
    /// <param name="domainType">The domain record type.</param>
    /// <param name="properties">The properties that are init-only.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60012, Level = LogLevel.Critical,
        Message = "{domain} refuses the implementation '{implementation}': its domain record {domainType} declares the properties {properties} as init-only, so a page of the domain cannot copy them and a save cannot set them. Give them setters",
        ClientMessage = "A domain refused an implementation whose domain record has init-only properties, so the host does not start")]
    public static partial IGenericMessage DomainRecordInitOnly(ILogger<T> logger, string domain, string implementation, string domainType, string properties);

    /// <summary>Logs the child lists a domain walked when it accepted an implementation (FDW-8314): what its save and read cascade through.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain the implementation attached to.</param>
    /// <param name="implementation">The implementation name.</param>
    /// <param name="configurationType">The implementation's configuration type.</param>
    /// <param name="count">How many lists were walked.</param>
    /// <param name="lists">Each list walked, as its parent, the list and the child type.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11963, Level = LogLevel.Trace,
        Message = "{domain} checked the implementation '{implementation}' ({configurationType}): {count} child lists walked, each with a mapper and a save command: {lists}")]
    public static partial IGenericMessage ChildListsWalked(ILogger<T> logger, string domain, string implementation, string configurationType, int count, string lists);

    /// <summary>
    /// Reports a registered implementation provider that cannot retire its rows without deleting
    /// them, which a new version of the domain row needs of it.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="name">The member being saved.</param>
    /// <param name="providerType">The provider that cannot supersede.</param>
    [MessageLogging(EventId = 90004, Level = LogLevel.Error,
        Message = "Implementation provider '{providerType}' cannot supersede its rows for '{name}'")]
    public static partial IGenericMessage ProviderCannotSupersede(ILogger<T> logger, string name, string providerType);

    /// <summary>
    /// Reports a count that came back from the gateway as a success carrying no number. A count of
    /// nothing is zero; no count at all is not an answer.
    /// </summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The container that was counted.</param>
    [MessageLogging(EventId = 61089, Level = LogLevel.Error,
        Message = "The count over {container} returned no number")]
    public static partial IGenericMessage CountReturnedNoResult(ILogger<T> logger, string container);

    /// <summary>A page of domain records was read from the domain table alone.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The domain record read.</param>
    /// <param name="skip">The page's offset.</param>
    /// <param name="take">The page's size.</param>
    /// <param name="returned">How many records the page holds.</param>
    /// <param name="total">How many records the query selects in all, or that no total was asked for.</param>
    [MessageLogging(EventId = 11024, Level = LogLevel.Trace,
        Message = "Read {typeName} page at {skip} (size {take}): {returned} row(s), total {total}")]
    public static partial IGenericMessage DomainPageRead(ILogger<T> logger, string typeName, int skip, int take, int returned, string total);

    // ── Reading a set of owners at once (FDW-3906) ──

    /// <summary>A child table's rows were read for a set of owners in the statements it takes, not one owner at a time.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container read.</param>
    /// <param name="ownerCount">How many owners the rows were read for.</param>
    /// <param name="rowCount">How many rows came back in all.</param>
    [MessageLogging(EventId = 11951, Level = LogLevel.Trace,
        Message = "Read {rowCount} row(s) of child container {container} for {ownerCount} owner(s)")]
    public static partial IGenericMessage SetChildrenRead(ILogger<T> logger, string container, int ownerCount, int rowCount);

    /// <summary>A set of implementations was read and composed.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation record read.</param>
    /// <param name="requested">How many domain rows were asked for.</param>
    /// <param name="found">How many of them have a current implementation.</param>
    [MessageLogging(EventId = 11952, Level = LogLevel.Debug,
        Message = "Read the {typeName} of {requested} domain row(s) as a set: {found} found")]
    public static partial IGenericMessage SetComposed(ILogger<T> logger, string typeName, int requested, int found);

    /// <summary>Two owners of one set hold the same key, so a child row could not be told apart between them.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The owners' container.</param>
    /// <param name="key">The key both hold.</param>
    [MessageLogging(EventId = 91719, Level = LogLevel.Error,
        Message = "Two owners in container '{container}' hold the key {key}, so their children cannot be told apart")]
    public static partial IGenericMessage SetOwnerKeyRepeated(ILogger<T> logger, string container, string key);

    /// <summary>The gateway provider states a key chunk size below one, so a set cannot be read in chunks of keys (FDW-4254).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="container">The container the set was read from.</param>
    /// <param name="keyChunkSize">The value the gateway provider states.</param>
    [MessageLogging(EventId = 61067, Level = LogLevel.Error,
        Message = "The configuration gateway provider states a key chunk size of {keyChunkSize} for a read of container '{container}'; a set read carries at least one key to a statement")]
    public static partial IGenericMessage KeyChunkSizeNotStated(ILogger<T> logger, string container, int keyChunkSize);

    /// <summary>A row read for a set has no value in the column that says which owner it hangs from.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The container the row was read from.</param>
    /// <param name="column">The column that holds the owner's key.</param>
    [MessageLogging(EventId = 91720, Level = LogLevel.Error,
        Message = "A row of container '{container}' has no value in '{column}', so the owner it hangs from is not known")]
    public static partial IGenericMessage SetChildKeyUnreadable(ILogger<T> logger, string container, string column);

    /// <summary>A row read for a set names an owner that is not in the set.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The container the row was read from.</param>
    /// <param name="key">The owner key the row holds.</param>
    [MessageLogging(EventId = 91721, Level = LogLevel.Error,
        Message = "A row of container '{container}' hangs from the owner key {key}, which is not one the read asked for")]
    public static partial IGenericMessage SetChildOrphaned(ILogger<T> logger, string container, string key);

    /// <summary>A member has more than one current implementation row in one container; a read of the member is refused, and a list takes the newest.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The container that holds the rows.</param>
    /// <param name="domainId">The member's durable id.</param>
    /// <param name="rowIds">The physical keys of the rows.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 91067, Level = LogLevel.Error,
        Message = "Container '{container}' holds more than one current row for the member {domainId}: rows {rowIds}. A read of the member is refused, and a list takes the newest; close the older rows")]
    public static partial IGenericMessage ImplementationRowsNotOne(ILogger<T> logger, string container, Guid domainId, string rowIds);

    /// <summary>A row was read for a set but the mapper built no record from it.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The container the row was read from.</param>
    [MessageLogging(EventId = 91066, Level = LogLevel.Error,
        Message = "A row of container '{container}' was read and the mapper built no record from it")]
    public static partial IGenericMessage SetRowNotBuilt(ILogger<T> logger, string container);

    /// <summary>A child collection hangs from its owner's durable Id and declares no cascade mode, so a save cannot tell whether the list is the full set (FDW-4240).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="ownerType">The owner's configuration type.</param>
    /// <param name="property">The owner's collection property.</param>
    /// <param name="container">The child container the collection is written to.</param>
    [MessageLogging(EventId = 21067, Level = LogLevel.Error,
        Message = "{ownerType}.{property} is written to '{container}', which hangs from its owner's durable Id, and declares no [ConfigurationChildCascade]; whether its list is the full set is not known")]
    public static partial IGenericMessage ChildCascadeModeNotDeclared(ILogger<T> logger, string ownerType, string property, string container);

    /// <summary>A child collection's declared cascade mode names no option of the cascade modes (FDW-4240).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="ownerType">The owner's configuration type.</param>
    /// <param name="property">The owner's collection property.</param>
    /// <param name="mode">The mode the collection names.</param>
    [MessageLogging(EventId = 61093, Level = LogLevel.Error,
        Message = "{ownerType}.{property} declares the cascade mode '{mode}', which is not Authoritative or UpsertOnly")]
    public static partial IGenericMessage ChildCascadeModeUnknown(ILogger<T> logger, string ownerType, string property, string mode);

    /// <summary>A child container that hangs from its owner's durable Id declares no Logical key of its own, so a child absent from the saved list cannot be named (FDW-4240).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container.</param>
    [MessageLogging(EventId = 61094, Level = LogLevel.Error,
        Message = "Container '{container}' hangs from its owner's durable Id and declares no Logical key of its own, so a child absent from a saved list cannot be named")]
    public static partial IGenericMessage ChildLogicalKeyNotDeclared(ILogger<T> logger, string container);

    /// <summary>A retire of a child a provider observes answered no durable Id for a row, so the removal cannot be told and the write fails (FDW-8006).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container.</param>
    [MessageLogging(EventId = 21070, Level = LogLevel.Error,
        Message = "A retire of container '{container}' answered no Logical key value, so the children removed cannot be told; the container declares a Logical key that the rows referring to it reference")]
    public static partial IGenericMessage ObservedChildIdNotAnswered(ILogger<T> logger, string container);

    /// <summary>A write left a member without children its provider observes, which are handed to it (FDW-8006).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain's implementation contract.</param>
    /// <param name="childType">The removed children's configuration type.</param>
    /// <param name="count">How many were removed.</param>
    [MessageLogging(EventId = 11956, Level = LogLevel.Debug,
        Message = "A write of a {domain} member removed {count} {childType} children; handing them to the provider")]
    public static partial IGenericMessage ChildrenRemoved(ILogger<T> logger, string domain, string childType, int count);

    /// <summary>A child collection that hangs from its owner's durable Id was left as it is when the owner's version was replaced (FDW-4240).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container.</param>
    /// <param name="owner">The owner's container.</param>
    [MessageLogging(EventId = 11953, Level = LogLevel.Debug,
        Message = "Rows of '{container}' hang from the durable Id of '{owner}' and stay current when its version is replaced")]
    public static partial IGenericMessage ChildrenKeptUnderDurableId(ILogger<T> logger, string container, string owner);

    /// <summary>The children of an authoritative collection that the saved list no longer carries were retired (FDW-4240).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container.</param>
    /// <param name="owner">The owner's key values.</param>
    /// <param name="count">How many children were retired.</param>
    [MessageLogging(EventId = 11954, Level = LogLevel.Debug,
        Message = "Retired {count} row(s) of '{container}' under {owner} that the saved list no longer carries")]
    public static partial IGenericMessage AbsentChildrenRetired(ILogger<T> logger, string container, string owner, int count);

    /// <summary>A page read stated that it leaves out what the provider fills from other domains, so the fill was not made (FDW-6124).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The implementation record read.</param>
    /// <param name="count">How many members of the page were left as their own rows hold them.</param>
    [MessageLogging(EventId = 11955, Level = LogLevel.Debug,
        Message = "The read of {count} {typeName} member(s) stated it leaves out what is filled from other domains; they hold only their own rows")]
    public static partial IGenericMessage FillLeftOut(ILogger<T> logger, string typeName, int count);

    /// <summary>A domain list was asked to search and its provider declares nothing to search (FDW-8143).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain's record type.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 21083, Level = LogLevel.Error,
        Message = "The '{domain}' list was asked to search, and its provider declares nothing to search",
        ClientMessage = "The '{domain}' list cannot be searched")]
    public static partial IGenericMessage SearchNotDeclared(ILogger<T> logger, string domain);

    /// <summary>A domain query filtered on a record's own description, and its provider declares no description (FDW-8148).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain's record type.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 21084, Level = LogLevel.Error,
        Message = "A query of the '{domain}' list filtered on the description, and its provider declares no description",
        ClientMessage = "The '{domain}' list cannot be filtered on its description")]
    public static partial IGenericMessage DescriptionFilterNotDeclared(ILogger<T> logger, string domain);

    /// <summary>A domain query's conditions on the records' own description were turned into conditions over the description table (FDW-8148).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain's record type.</param>
    /// <param name="descriptionType">The description type of the domain's records.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11962, Level = LogLevel.Trace,
        Message = "A query of the '{domain}' list filters on the {descriptionType} description in the same query")]
    public static partial IGenericMessage DescriptionFiltered(ILogger<T> logger, string domain, string descriptionType);

    /// <summary>A domain list's search was turned into its filter (FDW-8143).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="domain">The domain's record type.</param>
    /// <param name="fields">How many record fields are searched.</param>
    /// <param name="descriptions">How many description conditions the search holds.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11957, Level = LogLevel.Debug,
        Message = "The '{domain}' list is searched in {fields} record field(s) and {descriptions} description condition(s)")]
    public static partial IGenericMessage DomainListSearched(ILogger<T> logger, string domain, int fields, int descriptions);

    /// <summary>A current member on a list page has no implementation row, so the page is refused (FDW-8146).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration contract listed.</param>
    /// <param name="name">The member.</param>
    /// <param name="id">The member's durable id.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 91006, Level = LogLevel.Error,
        Message = "The {typeName} '{name}' ({id}) is current and has no implementation row, so the list page that holds it was refused",
        ClientMessage = "The list could not be read: one of its entries is not completely configured")]
    public static partial IGenericMessage ListedMemberWithoutImplementation(ILogger<T> logger, string typeName, string name, Guid id);

    /// <summary>A member was deleted while its list page was read, and the page leaves it out (FDW-8146).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="typeName">The configuration contract listed.</param>
    /// <param name="name">The member.</param>
    /// <param name="id">The member's durable id.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11958, Level = LogLevel.Debug,
        Message = "The {typeName} '{name}' ({id}) was deleted while its list page was read and is left out")]
    public static partial IGenericMessage ListedMemberGone(ILogger<T> logger, string typeName, string name, Guid id);

    /// <summary>The tenant column of a cited member's row holds something that is not an identifier (FDW-8979).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="exception">The exception the row reader threw; its text may carry the stored value, so it is only logged.</param>
    /// <param name="container">The container the row lives in.</param>
    /// <param name="id">The member's durable id.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 91102, Level = LogLevel.Error,
        Message = "The TenantId of the member {id} of '{container}' is not an identifier")]
    public static partial IGenericMessage DomainTenantNotAnIdentifier(ILogger<T> logger, Exception exception, string container, Guid id);

    /// <summary>A child collection's rows hang from the domain row and not from the implementation row (FDW-9499).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container.</param>
    /// <param name="domain">The domain container its owner key references.</param>
    /// <param name="implementation">The implementation container the record is read from.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11970, Level = LogLevel.Trace,
        Message = "Rows of '{container}' hang from the domain row in '{domain}', not from the rows of '{implementation}'")]
    public static partial IGenericMessage ChildOwnedByDomain(ILogger<T> logger, string container, string domain, string implementation);

    /// <summary>A child container declares an owner key to both the implementation container and the domain container, so which row owns it is not configured (FDW-9499).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container.</param>
    /// <param name="implementation">The implementation container.</param>
    /// <param name="domain">The domain container.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 91715, Level = LogLevel.Error,
        Message = "'{container}' declares a key to both '{implementation}' and its domain '{domain}'; the data store configuration must state one owner")]
    public static partial IGenericMessage ChildOwnerAmbiguous(ILogger<T> logger, string container, string implementation, string domain);

    /// <summary>A child container owned by the domain row references a field of it other than its durable Id, so its rows would not outlive the domain row's versions (FDW-9499).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="container">The child container.</param>
    /// <param name="domain">The domain container.</param>
    /// <param name="key">The owner key the child declares to the domain container.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 91716, Level = LogLevel.Error,
        Message = "'{container}' hangs from the domain '{domain}' through its key '{key}', which references one version of the domain row and not its durable Id; a child of the domain row must reference its Logical key")]
    public static partial IGenericMessage DomainChildNotDurable(ILogger<T> logger, string container, string domain, string key);
}
