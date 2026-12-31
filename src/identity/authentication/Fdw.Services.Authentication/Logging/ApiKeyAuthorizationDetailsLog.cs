using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Logging;

/// <summary>
/// The store of the authorization details an API key was created with (FDW-9649). Only key ids and counts appear, never a key.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHENTICATION")]
internal static partial class ApiKeyAuthorizationDetailsLog<T>
{
    /// <summary>Logs that a key's details could not be stored.</summary>
    [MessageLogging(EventId = 91330, Level = LogLevel.Error,
        Message = "The authorization details of API key {keyId} could not be stored",
        ClientMessage = "The key's authorization details could not be stored")]
    internal static partial IGenericMessage StoreFailed(ILogger<T> logger, Guid keyId);

    /// <summary>Logs that a key's details could not be read.</summary>
    [MessageLogging(EventId = 91331, Level = LogLevel.Error,
        Message = "The authorization details of API key {keyId} could not be read",
        ClientMessage = "The key's authorization details could not be read")]
    internal static partial IGenericMessage ReadFailed(ILogger<T> logger, Guid keyId);

    /// <summary>Logs that the details stored for a key are not authorization details this host can read.</summary>
    [MessageLogging(EventId = 91332, Level = LogLevel.Error,
        Message = "The authorization details stored for API key {keyId} cannot be read: they are not RFC 9396 details of the types this host declares",
        ClientMessage = "The key's stored authorization details cannot be read")]
    internal static partial IGenericMessage StoredUnreadable(ILogger<T> logger, Guid keyId);

    /// <summary>Logs that more than one row of details is stored for one key.</summary>
    [MessageLogging(EventId = 91333, Level = LogLevel.Error,
        Message = "{count} rows of authorization details are stored for API key {keyId}; a key has at most one",
        ClientMessage = "The key's stored authorization details cannot be read")]
    internal static partial IGenericMessage MoreThanOneRow(ILogger<T> logger, Guid keyId, int count);

    /// <summary>
    /// Logs that a key states authorization details and none are stored for it (FDW-9649): it is refused, never read as stating none, which
    /// would carry everything its owner is granted.
    /// </summary>
    [MessageLogging(EventId = 51334, Level = LogLevel.Error,
        Message = "The {kind} API key {keyId} was created with authorization details and none are stored for it, so it is refused",
        ClientMessage = "This key's authorization details cannot be found, so the key is refused")]
    internal static partial IGenericMessage StatedDetailsMissing(ILogger<T> logger, string kind, Guid keyId);

    /// <summary>Logs that a key's details were stored.</summary>
    [MessageLogging(EventId = 11330, Level = LogLevel.Information,
        Message = "Stored {count} authorization detail(s) for API key {keyId}")]
    internal static partial IGenericMessage Stored(ILogger<T> logger, Guid keyId, int count);

    /// <summary>Logs that a key's details were read.</summary>
    [MessageLogging(EventId = 11331, Level = LogLevel.Trace,
        Message = "Read {count} authorization detail(s) of API key {keyId}")]
    internal static partial IGenericMessage DetailsRead(ILogger<T> logger, Guid keyId, int count);
}
