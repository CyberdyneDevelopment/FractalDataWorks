using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Descriptions.Logging;

/// <summary>MessageLogging for the descriptions service (FDW-6120).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DESC")]
public static partial class DescriptionsLog<T>
{
    /// <summary>Logs that a description is being saved.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="key">The description's key as text.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11900, Level = LogLevel.Trace, Message = "Saving the description '{key}'")]
    public static partial IGenericMessage Saving(ILogger<T> logger, string key);

    /// <summary>Logs that a description was saved.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="key">The description's key as text.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11901, Level = LogLevel.Information, Message = "The description '{key}' was saved")]
    public static partial IGenericMessage Saved(ILogger<T> logger, string key);

    /// <summary>Logs that a description was deleted.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="key">The description's key as text.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11902, Level = LogLevel.Information, Message = "The description '{key}' was deleted")]
    public static partial IGenericMessage Deleted(ILogger<T> logger, string key);

    /// <summary>Logs that the descriptions of a set of things are being read for a fill.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="type">The description type.</param>
    /// <param name="count">How many keys the read names.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11905, Level = LogLevel.Trace, Message = "Reading the {type} descriptions of {count} things for a fill")]
    public static partial IGenericMessage ReadingMany(ILogger<T> logger, string type, int count);

    /// <summary>Logs that a description type states no read permission, which stops the host when it initializes.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="type">The description type.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60343, Level = LogLevel.Critical,
        Message = "The description type '{type}' states no read permission; every description type states the permission that reads a thing of it, because a read of a thing of that type is asked the platform's authorization with it; fix the type's declaration; the host does not start",
        ClientMessage = "A description type states no read permission, so the host does not start")]
    public static partial IGenericMessage ReadPermissionNotStated(ILogger<T> logger, string type);

    /// <summary>Logs that the part length a host declared cannot hold a character, which stops the host when it registers the Descriptions service type.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="partLength">The part length declared.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60344, Level = LogLevel.Critical,
        Message = "The description part length is {partLength}; a part holds at least one character; set DescriptionServiceTypes.PartLength to 1 or more before the Descriptions service type is registered; the host does not start",
        ClientMessage = "The description part length is not valid, so the host does not start")]
    public static partial IGenericMessage PartLengthInvalid(ILogger<T> logger, int partLength);

    /// <summary>Logs that a description is being saved as more than one part.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="key">The description's key as text.</param>
    /// <param name="parts">How many parts the text was split into.</param>
    /// <param name="removed">How many parts above those the description had before, which the save removes.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11907, Level = LogLevel.Trace, Message = "The description '{key}' is saved as {parts} part(s), and {removed} part(s) it had above those are removed")]
    public static partial IGenericMessage SavedAsParts(ILogger<T> logger, string key, int parts, int removed);

    /// <summary>Logs how the descriptions of an owner's things of one type were kept in step with the owner's save (FDW-6589).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="type">The description type.</param>
    /// <param name="ownerId">The owner's logical Id.</param>
    /// <param name="things">How many things the save handed over.</param>
    /// <param name="written">How many descriptions were new or changed, and written.</param>
    /// <param name="removed">How many description parts were removed: things no longer held, emptied texts, and parts above a shorter text.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11906, Level = LogLevel.Trace, Message = "The {type} descriptions owned by {ownerId}: {things} thing(s) handed over, {written} written, {removed} part(s) removed")]
    public static partial IGenericMessage DescribedOwned(ILogger<T> logger, string type, Guid ownerId, int things, int written, int removed);

    /// <summary>Logs that a domain list is searched in descriptions (FDW-8143).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="type">The description type of the list's things.</param>
    /// <param name="contained">How many contained description types the domain declares.</param>
    /// <param name="reach">How far the search reaches.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11908, Level = LogLevel.Trace, Message = "Searching the {type} descriptions, with {contained} contained type(s) declared and reach '{reach}'")]
    public static partial IGenericMessage Searching(ILogger<T> logger, string type, int contained, string reach);

    /// <summary>Logs that a condition on a record's own description is written, with no search reach read (FDW-8148).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="type">The description type of the record.</param>
    /// <param name="match">How the text is compared.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11909, Level = LogLevel.Trace, Message = "Writing a condition on the own {type} description, compared by {match}")]
    public static partial IGenericMessage Describing(ILogger<T> logger, string type, string match);

    /// <summary>Logs that the search reach setting could not be read, so no search is made (FDW-8143).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="reason">Why the read failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91402, Level = LogLevel.Error,
        Message = "The setting '{setting}' could not be read, so how far the search reaches is not known: {reason}",
        ClientMessage = "The setting '{setting}' could not be read, so the search was not made")]
    public static partial IGenericMessage SearchReachUnread(ILogger<T> logger, string setting, string reason);

    /// <summary>Logs that the search reach setting states a value that is no reach (FDW-8143).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="value">The value stated.</param>
    /// <param name="choices">The values the setting takes.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61401, Level = LogLevel.Error,
        Message = "The setting '{setting}' states '{value}', which is none of {choices}",
        ClientMessage = "The setting '{setting}' states '{value}', which is none of {choices}")]
    public static partial IGenericMessage SearchReachUnknown(ILogger<T> logger, string setting, string value, string choices);

    /// <summary>Logs that the service that reads the search reach setting cannot be built, so no search is made: the host lacks a service it needs (FDW-8143).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="exception">The container's refusal.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="reason">The container's reason.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61402, Level = LogLevel.Error,
        Message = "The setting '{setting}' could not be read, so the search was not made: the service that reads it cannot be built ({reason}); register the authorization service type (Fdw.Services.Authorization), which registers IOrganizationScope",
        ClientMessage = "The setting '{setting}' could not be read, so the search was not made")]
    public static partial IGenericMessage SearchReachServiceUnavailable(ILogger<T> logger, Exception exception, string setting, string reason);

    /// <summary>Logs that a data store holds a searched domain's table and does not declare the descriptions container once, so the host does not start (FDW-8143).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <param name="dataStore">The data store.</param>
    /// <param name="searched">The domain's table container.</param>
    /// <param name="container">The descriptions container.</param>
    /// <param name="declared">How many times the store declares it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60345, Level = LogLevel.Critical,
        Message = "The data store '{dataStore}' declares the container '{searched}' and declares the container '{container}' {declared} times: the list of '{searched}' reads both in one query, so declare '{container}' in that store exactly once, in its schema file")]
    public static partial IGenericMessage ContainerNotDeclared(ILogger<T> logger, string dataStore, string searched, string container, int declared);

    /// <summary>Logs that a platform administrator's write of a system-owned description runs with a system session, after the thing's own save (FDW-8411).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="caller">The platform administrator's user id.</param>
    /// <param name="type">The description type.</param>
    /// <param name="thingId">The thing described.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11910, Level = LogLevel.Information,
        Message = "User '{caller}' writes the {type} description of {thingId}, which the system tenant owns, with a system session, as SystemOwnedDescriptionAdministration allows")]
    public static partial IGenericMessage SystemOwnedWritten(ILogger<T> logger, string caller, string type, Guid thingId);

    /// <summary>
    /// The caller's unit cannot see the owning row of a description a platform administrator writes, so it is read once more in a system session for the system
    /// tenant (FDW-9431): a row policy hides a system-tenant row from the caller's session. Only a system-tenant row found there makes the write system-owned.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="type">The description type.</param>
    /// <param name="thingId">The thing described.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11911, Level = LogLevel.Trace,
        Message = "The owning row of the {type} description of {thingId} is not visible to the caller's unit; reading it in the system scope")]
    public static partial IGenericMessage OwningRowReadInSystemScope(ILogger<T> logger, string type, Guid thingId);
}
