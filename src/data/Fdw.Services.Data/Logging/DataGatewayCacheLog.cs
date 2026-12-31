using System;
using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// MessageLogging for DataGateway caching operations.
/// EventId range: 7180-7189
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataGatewayCacheLog<T>
{
    /// <summary>Logs a cache hit for a DataGateway query.</summary>
    [MessageLogging(
        EventId = 11027,
        Level = LogLevel.Debug,
        Message = "DataGateway cache hit for key '{cacheKey}'")]
    public static partial IGenericMessage CacheHit(ILogger<T> logger, string cacheKey);

    /// <summary>Logs a cache miss and population for a DataGateway query.</summary>
    [MessageLogging(
        EventId = 11028,
        Level = LogLevel.Debug,
        Message = "DataGateway cache miss for key '{cacheKey}', caching for {cacheDuration}")]
    public static partial IGenericMessage CacheMiss(ILogger<T> logger, string cacheKey, TimeSpan cacheDuration);

    /// <summary>Logs a read that waited for the same read already running, instead of running it again.</summary>
    // Why Debug: a per-read outcome, like the cache hit it stands in for; 10001 is the catalog's Informational.
    [MessageLogging(
        EventId = 10001,
        Level = LogLevel.Debug,
        Message = "DataGateway read for key '{cacheKey}' joined the read already in flight")]
    public static partial IGenericMessage InFlightJoined(ILogger<T> logger, string cacheKey);

    /// <summary>
    /// Logs a read whose result was not kept, because a tag it depends on was invalidated after the read began: the
    /// result may be from before that write (FDW-4782).
    /// </summary>
    // Why Debug: a per-read outcome, like the cache miss it replaces.
    [MessageLogging(
        EventId = 11307,
        Level = LogLevel.Debug,
        Message = "DataGateway result for key '{cacheKey}' was not cached: tag '{tag}' was invalidated while it was being read")]
    public static partial IGenericMessage StaleResultNotKept(ILogger<T> logger, string cacheKey, string tag);

    /// <summary>Logs tag-based cache invalidation with eviction count.</summary>
    [MessageLogging(
        EventId = 11029,
        Level = LogLevel.Information,
        Message = "DataGateway cache invalidated tag '{tag}', {evictedCount} keys removed")]
    public static partial IGenericMessage TagInvalidated(ILogger<T> logger, string tag, int evictedCount);

    /// <summary>Logs full cache invalidation with eviction count.</summary>
    [MessageLogging(
        EventId = 11030,
        Level = LogLevel.Information,
        Message = "DataGateway cache invalidated all entries, {evictedCount} keys removed")]
    public static partial IGenericMessage AllInvalidated(ILogger<T> logger, int evictedCount);

    /// <summary>Logs when cache key computation fails for a command.</summary>
    [MessageLogging(
        EventId = 91002,
        Level = LogLevel.Warning,
        Message = "DataGateway cache key computation failed for {commandType} on '{containerName}': {error}")]
    public static partial IGenericMessage KeyComputationFailed(
        ILogger<T> logger,
        string commandType,
        string containerName,
        string error);

    /// <summary>
    /// Logs when the cache partition for the calling principal cannot be resolved, so the read
    /// cannot be safely cached or served from cache.
    /// </summary>
    /// <remarks>
    /// Error, not warning, and the caller fails the read rather than continuing uncached: an
    /// unresolvable partition means the gateway cannot tell which callers may share a result. A
    /// read that proceeds without one either poisons the cache for other principals or is served a
    /// result belonging to a different visibility scope, so there is no safe degraded mode.
    /// </remarks>
    [MessageLogging(
        EventId = 91003,
        Level = LogLevel.Error,
        Message = "DataGateway cannot resolve a cache partition for connection '{connectionName}': {reason}")]
    public static partial IGenericMessage CachePartitionUnavailable(
        ILogger<T> logger,
        string connectionName,
        string reason);
}
