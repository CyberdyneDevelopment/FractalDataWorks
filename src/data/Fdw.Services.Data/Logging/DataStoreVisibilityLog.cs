using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// Messages for the organizations a data store is narrowed to: the visibility group that stands for them, read and made in the configuration store.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataStoreVisibilityLog<T>
{
    /// <summary>Logs that a visibility group was made for a set of organizations no group stood for yet.</summary>
    [MessageLogging(EventId = 11871, Level = LogLevel.Information, Message = "Visibility group {groupId} was made for {organizationCount} organization(s)")]
    public static partial IGenericMessage GroupMade(ILogger<T> logger, Guid groupId, int organizationCount);

    /// <summary>Logs that the visibility groups could not be read.</summary>
    [MessageLogging(EventId = 71871, Level = LogLevel.Error, Message = "The visibility groups could not be read: {reason}", ClientMessage = "The organizations that may see the data store could not be read")]
    public static partial IGenericMessage GroupsNotRead(ILogger<T> logger, string reason);

    /// <summary>Logs that a visibility group could not be made.</summary>
    [MessageLogging(EventId = 71872, Level = LogLevel.Error, Message = "Visibility group {groupId} could not be made: {reason}", ClientMessage = "The organizations that may see the data store could not be saved")]
    public static partial IGenericMessage GroupNotMade(ILogger<T> logger, Guid groupId, string reason);

    /// <summary>Logs that a request named an organization that does not exist.</summary>
    [MessageLogging(EventId = 21871, Level = LogLevel.Warning, Message = "Data store {dataStoreName} cannot be narrowed to organization {organizationId}: there is no such organization",
        ClientMessage = "Data store {dataStoreName} cannot be narrowed to organization {organizationId}: there is no such organization")]
    public static partial IGenericMessage OrganizationNotFound(ILogger<T> logger, string dataStoreName, Guid organizationId);

    /// <summary>Logs that a request named an organization of a tenant other than the data store's.</summary>
    [MessageLogging(EventId = 21872, Level = LogLevel.Warning, Message = "Data store {dataStoreName} cannot be narrowed to organization {organizationId}: it is an organization of another tenant",
        ClientMessage = "Data store {dataStoreName} cannot be narrowed to organization {organizationId}: it is an organization of another tenant")]
    public static partial IGenericMessage OrganizationOfAnotherTenant(ILogger<T> logger, string dataStoreName, Guid organizationId);
}
