namespace Fdw.Web.Clients.Abstractions;

using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

/// <summary>
/// MessageLogging for HTTP API client operations.
/// </summary>
/// <remarks>
/// Every message carries the ABSOLUTE request URI (base address + path) — a relative path alone
/// hides which host/port the client actually targeted, which is exactly the detail needed when a
/// misconfigured base address is the fault (a stale local base address was invisible for three
/// diagnosis cycles before this). Exception-carrying messages also inline <c>{error}</c>
/// (<see cref="Exception.Message"/>) so the single failure line names its cause — the flattened
/// message flows into the returned <see cref="IGenericMessage"/> and is what upstream services
/// (e.g. the scheduler's dispatch retry) surface.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ABSTRACTIONS9")]
public static partial class ClientLog<T>
{
    /// <summary>
    /// Logged at Trace level before sending an HTTP request.
    /// </summary>
    [MessageLogging(
        EventId = 11000,
        Level = LogLevel.Trace,
        Message = "Sending {method} request to {uri}")]
    public static partial IGenericMessage SendingRequest(
        ILogger<T> logger,
        string method,
        string uri);

    /// <summary>
    /// Logged at Debug level when an HTTP response is received.
    /// </summary>
    [MessageLogging(
        EventId = 11001,
        Level = LogLevel.Debug,
        Message = "{method} request to {uri} received response {statusCode}")]
    public static partial IGenericMessage ResponseReceived(
        ILogger<T> logger,
        string method,
        string uri,
        int statusCode);

    /// <summary>
    /// Logged at Information level when an HTTP request completes successfully.
    /// </summary>
    [MessageLogging(
        EventId = 11002,
        Level = LogLevel.Information,
        Message = "{method} request to {uri} completed successfully")]
    public static partial IGenericMessage RequestCompleted(
        ILogger<T> logger,
        string method,
        string uri);

    /// <summary>
    /// Logged at Information level when the caller's own token cancels an HTTP request (FDW-6063). A cancel is not a failure: the call
    /// returns a cancelled result, which carries the cancelled code (10010), and this line stays its reason.
    /// </summary>
    [MessageLogging(
        EventId = 11003,
        Level = LogLevel.Information,
        Message = "{method} request to {uri} was cancelled by its caller")]
    public static partial IGenericMessage RequestCancelled(
        ILogger<T> logger,
        string method,
        string uri);

    /// <summary>
    /// Logged at Warning level when an HTTP request returns a non-success status code.
    /// </summary>
    [MessageLogging(
        EventId = 71000,
        Level = LogLevel.Error,
        Message = "{method} request to {uri} returned non-success status {statusCode}")]
    public static partial IGenericMessage RequestNonSuccess(
        ILogger<T> logger,
        string method,
        string uri,
        int statusCode);

    /// <summary>
    /// Logged at Error level when an HTTP request fails due to a network or protocol error —
    /// the flattened <paramref name="error"/> names the transport cause (connection refused,
    /// name resolution, TLS, timeout) in the message itself.
    /// </summary>
    [MessageLogging(
        EventId = 71002,
        Level = LogLevel.Error,
        Message = "{method} request to {uri} failed with HTTP error: {error}")]
    public static partial IGenericMessage HttpRequestFailed(
        ILogger<T> logger,
        Exception ex,
        string method,
        string uri,
        string error);

    /// <summary>
    /// Logged at Error level when JSON serialization or deserialization fails.
    /// </summary>
    [MessageLogging(
        EventId = 91000,
        Level = LogLevel.Error,
        Message = "{method} request to {uri} failed with serialization error: {error}")]
    public static partial IGenericMessage DeserializationFailed(
        ILogger<T> logger,
        Exception ex,
        string method,
        string uri,
        string error);

    /// <summary>
    /// Logged at Error level when an unexpected exception occurs during an HTTP request —
    /// the unknown is caught, flattened into <paramref name="error"/>, and RETURNED in the
    /// failure result (never rethrown).
    /// </summary>
    [MessageLogging(
        EventId = 91001,
        Level = LogLevel.Error,
        Message = "{method} request to {uri} failed with unexpected error: {error}")]
    public static partial IGenericMessage UnexpectedError(
        ILogger<T> logger,
        Exception ex,
        string method,
        string uri,
        string error);

    /// <summary>
    /// Logged at Error level when a 2xx response deserializes to a null body,
    /// so the failure names the real condition instead of a fabricated status code.
    /// </summary>
    [MessageLogging(
        EventId = 91002,
        Level = LogLevel.Error,
        Message = "{method} request to {uri} returned a null response body")]
    public static partial IGenericMessage NullResponseBody(
        ILogger<T> logger,
        string method,
        string uri);

    /// <summary>
    /// Logged at Error level when a list response is neither a JSON array nor an
    /// items envelope — a shape mismatch, not an exception, so no Exception parameter.
    /// </summary>
    [MessageLogging(
        EventId = 91003,
        Level = LogLevel.Error,
        Message = "{method} response from {uri} was neither an array nor an items envelope")]
    public static partial IGenericMessage ResponseShapeUnrecognized(
        ILogger<T> logger,
        string method,
        string uri);

    /// <summary>
    /// Logs a streamed page whose server reported, after its items, that it ended early. The items
    /// received are not the whole page, so they are not handed back as if they were.
    /// </summary>
    /// <param name="logger">The logger instance to write to.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="uri">The request URI.</param>
    /// <param name="error">The error the server wrote after the items.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71003,
        Level = LogLevel.Error,
        Message = "{method} response from {uri} ended early: {error}")]
    public static partial IGenericMessage PageEndedEarly(
        ILogger<T> logger,
        string method,
        string uri,
        string error);

    /// <summary>
    /// Logged at Information level when an upstream answered a non-success status with a body that starts like a JSON object
    /// but does not parse. The body gives no reason a caller may be shown; the coded failure for the status is kept.
    /// </summary>
    [MessageLogging(
        EventId = 11006,
        Level = LogLevel.Information,
        Message = "{method} request to {uri} answered with an error body that is not valid JSON: {error}")]
    public static partial IGenericMessage UpstreamBodyNotJson(
        ILogger<T> logger,
        Exception ex,
        string method,
        string uri,
        string error);

    /// <summary>
    /// Logged at Error level when a list endpoint answered a page that says another page follows and holds no item, so reading on would ask for the same page again (FDW-8831).
    /// </summary>
    [MessageLogging(
        EventId = 71005,
        Level = LogLevel.Error,
        Message = "{method} response from {uri} says another page follows and holds no item, so the list cannot be read to its end")]
    public static partial IGenericMessage PageDidNotAdvance(
        ILogger<T> logger,
        string method,
        string uri);

    /// <summary>
    /// Logged at Error level when a list endpoint answered a page that starts from another skip than the one asked, as a host that ignores <c>skip</c> does, so reading on would
    /// read the same page again (FDW-8961).
    /// </summary>
    [MessageLogging(
        EventId = 71006,
        Level = LogLevel.Error,
        Message = "{method} response from {uri} is the page from {answered}, not from the {asked} asked for, so the list cannot be read to its end")]
    public static partial IGenericMessage PageNotFromTheSkipAsked(
        ILogger<T> logger,
        string method,
        string uri,
        int answered,
        int asked);
}
