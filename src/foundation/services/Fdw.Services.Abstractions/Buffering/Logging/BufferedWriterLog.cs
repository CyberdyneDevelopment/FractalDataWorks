using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Buffering.Logging;

/// <summary>What a buffered writer logs (FDW-9639): a call queued, refused or made after its scope's end, a write that failed, and its drain.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("BUFFER")]
public static partial class BufferedWriterLog<T>
{
    /// <summary>A call was queued to be written in the background.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="call">The member called.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 19640, Level = LogLevel.Trace, Message = "{writer}.{call} was queued to be written")]
    public static partial IGenericMessage CallQueued(ILogger<T> logger, string writer, string call);

    /// <summary>The writer was drained: every call it held was written.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 19641, Level = LogLevel.Debug, Message = "{writer} was drained: every call it held was written")]
    public static partial IGenericMessage Drained(ILogger<T> logger, string writer);

    /// <summary>The host is stopping and drains its Host-scoped writers.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="writers">How many writers it drains.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 19642, Level = LogLevel.Information, Message = "The host is stopping: {writers} buffered writer(s) write what they hold, within the stop grace period")]
    public static partial IGenericMessage HostWritersDraining(ILogger<T> logger, int writers);

    /// <summary>A call into a full queue was refused by the Refuse rule, and is not written.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="call">The member called.</param>
    /// <param name="capacity">How many calls the queue holds.</param>
    /// <returns>The message.</returns>
    // Why Warning: the caller goes on and only this call's record is missing; the writer keeps writing the calls it holds.
    [MessageLogging(EventId = 89639, Level = LogLevel.Warning, Message = "{writer}.{call} was refused: the queue is full ({capacity} call(s)) and its rule is Refuse; it is not written")]
    public static partial IGenericMessage CallRefused(ILogger<T> logger, string writer, string call, int capacity);

    /// <summary>A call was made after its scope's end had drained the writer, and is not written.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="call">The member called.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 99639, Level = LogLevel.Error, Message = "{writer}.{call} was made after its scope's end drained the writer; it is not written")]
    public static partial IGenericMessage CallAfterEnd(ILogger<T> logger, string writer, string call);

    /// <summary>A queued call failed in its store, and the writer goes on with the next.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">What the store threw.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="call">The member called.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 79640, Level = LogLevel.Error, Message = "{writer}.{call} was not written: the store failed")]
    public static partial IGenericMessage WriteFailedInStore(ILogger<T> logger, Exception exception, string writer, string call);

    /// <summary>A queued call timed out, and the writer goes on with the next.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The timeout.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="call">The member called.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 119640, Level = LogLevel.Error, Message = "{writer}.{call} was not written: it timed out")]
    public static partial IGenericMessage WriteTimedOut(ILogger<T> logger, Exception exception, string writer, string call);

    /// <summary>A queued call found the DI scope that holds its inner writer disposed, and the writer goes on with the next.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">What the disposed scope threw.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="call">The member called.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 99640, Level = LogLevel.Error, Message = "{writer}.{call} was not written: the scope that holds its inner writer was disposed before it was written")]
    public static partial IGenericMessage WriteScopeEnded(ILogger<T> logger, Exception exception, string writer, string call);

    /// <summary>The drain reached its limit before every call was written: the scope ends without them.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="unwritten">How many calls were not written.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="seconds">The drain limit, in seconds.</param>
    /// <returns>The message.</returns>
    // Why Warning: the scope returns its own result; only the calls past the limit are missing, and this line says how many.
    [MessageLogging(EventId = 119639, Level = LogLevel.Warning, Message = "{unwritten} call(s) of {writer} were not written within the drain limit ({seconds} seconds) or the host's stop; the scope ends without them")]
    public static partial IGenericMessage DrainGaveUp(ILogger<T> logger, int unwritten, string writer, double seconds);

    /// <summary>The option that owns a buffered writer declares no queue capacity for it: the host does not start.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="option">The option that owns the writer.</param>
    /// <param name="field">The key of the capacity.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 69639, Level = LogLevel.Critical,
        Message = "The {option} option declares no whole number of at least 1 for {field}, the queue capacity of {writer}; declare one in its DeclaredDefaults or state it with ServiceTypeDefaults.Override before Register; the host does not start")]
    public static partial IGenericMessage CapacityNotDeclared(ILogger<T> logger, string writer, string option, string field);

    /// <summary>The option that owns a buffered writer declares no drain limit for it: the host does not start.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="writer">The buffered interface.</param>
    /// <param name="option">The option that owns the writer.</param>
    /// <param name="field">The key of the drain limit, in seconds.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 69640, Level = LogLevel.Critical,
        Message = "The {option} option declares no whole number of at least 1 for {field}, the drain limit in seconds of {writer}; declare one in its DeclaredDefaults or state it with ServiceTypeDefaults.Override before Register; the host does not start")]
    public static partial IGenericMessage DrainSecondsNotDeclared(ILogger<T> logger, string writer, string option, string field);
}
