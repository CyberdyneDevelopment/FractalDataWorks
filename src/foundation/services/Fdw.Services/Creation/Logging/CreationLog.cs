using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Creation.Logging;

/// <summary>MessageLogging for <see cref="CreationRun"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SERVICES")]
public static partial class CreationLog<T>
{
    /// <summary>Logs that a thing was created with every part it asked for.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">What was created.</param>
    /// <param name="createdId">Its id.</param>
    /// <param name="parts">How many parts were made with it.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11790, Level = LogLevel.Information, Message = "Created {name} ({createdId}) with {parts} parts")]
    public static partial IGenericMessage Created(ILogger<T> logger, string name, Guid createdId, int parts);

    /// <summary>Says that nothing was created, because the request was cancelled first.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">What was to be created.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11791, Level = LogLevel.Warning, Message = "Nothing was created for {name}: the request was cancelled before anything was written")]
    public static partial IGenericMessage NotStarted(ILogger<T> logger, string name);

    /// <summary>Refuses a request that names a part nothing in the host makes.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">What was to be created.</param>
    /// <param name="part">The part.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 21790, Level = LogLevel.Error,
        Message = "Nothing was created for {name}: it asks for '{part}', and this host has no package that makes it",
        ClientMessage = "The request asks for '{part}', which this server cannot make")]
    public static partial IGenericMessage PartNotAvailable(ILogger<T> logger, string name, string part);

    /// <summary>Logs that a part failed and what was made is being removed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">What was being created.</param>
    /// <param name="part">The part that failed.</param>
    /// <param name="reason">Why it failed.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 61790, Level = LogLevel.Error, Message = "Creating {name} failed at '{part}': {reason}; what was made is being removed again")]
    public static partial IGenericMessage Undoing(ILogger<T> logger, string name, string part, string? reason);

    /// <summary>Logs that something could not be removed again.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">What was being created.</param>
    /// <param name="what">What was left.</param>
    /// <param name="reason">Why it could not be removed.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 61791, Level = LogLevel.Critical, Message = "'{what}' of {name} could not be removed again: {reason}; remove it by hand")]
    public static partial IGenericMessage NotRemoved(ILogger<T> logger, string name, string what, string? reason);

    /// <summary>Says that a creation failed and left something behind.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">What was being created.</param>
    /// <param name="left">What was left.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 61792, Level = LogLevel.Critical,
        Message = "{name} was left half made: a part failed and these could not be removed again: {left}; a repeat of the request may be refused as a duplicate",
        ClientMessage = "Creating it failed, and these could not be removed again: {left}. Sending the request again may be refused until they are removed by hand")]
    public static partial IGenericMessage LeftHalfMade(ILogger<T> logger, string name, string left);
}
