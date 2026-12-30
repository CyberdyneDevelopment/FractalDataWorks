using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Authentication.Steps;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Logging;

/// <summary>
/// MessageLogging for fetching an authority's signing keys.
/// </summary>
/// <remarks>EventId range: 91172–91174; log lines 11293–11295 (band 1)</remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHENTICATION")]
internal static partial class SigningKeyLog<T>
{
    /// <summary>Keys were fetched and cached.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jwksUri">Where they came from.</param>
    /// <param name="keyCount">How many were published.</param>
    [MessageLogging(EventId = 11293, Level = LogLevel.Debug,
        Message = "Fetched {keyCount} signing key(s) from {jwksUri}")]
    internal static partial IGenericMessage Fetched(
        ILogger<T> logger, string jwksUri, int keyCount);

    /// <summary>Cached keys satisfied the request without a fetch.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jwksUri">The key document.</param>
    [MessageLogging(EventId = 11294, Level = LogLevel.Trace,
        Message = "Served cached signing keys for {jwksUri}")]
    internal static partial IGenericMessage ServedFromCache(
        ILogger<T> logger, string jwksUri);

    /// <summary>A forced refresh was declined because one happened recently.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jwksUri">The key document.</param>
    [MessageLogging(EventId = 11295, Level = LogLevel.Debug,
        Message = "A refresh of {jwksUri} was throttled; the cached keys were returned")]
    internal static partial IGenericMessage RefreshThrottled(
        ILogger<T> logger, string jwksUri);

    /// <summary>The authority published no usable signing keys.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jwksUri">The key document.</param>
    // Critical, not Error: An authority publishing no keys can have nothing verified against it. The service is running and cannot do the
    // one thing it exists for.
    [MessageLogging(EventId = 91172, Level = LogLevel.Critical,
        Message = "{jwksUri} published no usable signing keys")]
    internal static partial IGenericMessage NoKeysPublished(
        ILogger<T> logger, string jwksUri);

    /// <summary>The key document could not be fetched.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jwksUri">The key document.</param>
    /// <param name="failure">The kind of failure.</param>
    [MessageLogging(EventId = 91173, Level = LogLevel.Error,
        Message = "Could not fetch signing keys from {jwksUri}: {failure}")]
    internal static partial IGenericMessage FetchFailed(
        ILogger<T> logger, string jwksUri, string failure);

    /// <summary>No key document location was supplied.</summary>
    /// <param name="logger">The logger.</param>
    [MessageLogging(EventId = 91174, Level = LogLevel.Error,
        Message = "A key document location must be supplied")]
    internal static partial IGenericMessage UriMissing(ILogger<T> logger);
}
