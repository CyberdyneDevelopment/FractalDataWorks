using System;
using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Data.DataStores.Rest.Logging;

/// <summary>
/// Static logger class for REST schema importer messages (OpenAPI and OData).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("REST")]
public static partial class RestImporterLogger<T>
{
    // OpenAPI Events: 2100-2119
    [MessageLogging(
        EventId = 11000,
        Level = LogLevel.Information,
        Message = "Starting OpenAPI schema import from: {source}",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage OpenApiImportStarted(ILogger<T> logger, string source);

    [MessageLogging(
        EventId = 11001,
        Level = LogLevel.Information,
        Message = "Completed OpenAPI schema import for API '{apiName}': {endpointCount} endpoints imported",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage OpenApiImportCompleted(ILogger<T> logger, string apiName, int endpointCount);

    [MessageLogging(
        EventId = 71000,
        Level = LogLevel.Error,
        Message = "OpenAPI schema import failed")]
    public static partial IGenericMessage OpenApiImportFailed(ILogger<T> logger, Exception exception);

    [MessageLogging(
        EventId = 11002,
        Level = LogLevel.Information,
        Message = "Fetched OpenAPI spec from {source} ({size} bytes)",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage OpenApiFetched(ILogger<T> logger, string source, long size);

    [MessageLogging(
        EventId = 71001,
        Level = LogLevel.Error,
        Message = "Failed to fetch OpenAPI spec from {source}")]
    public static partial IGenericMessage OpenApiFetchFailed(ILogger<T> logger, Exception exception, string source);

    [MessageLogging(
        EventId = 91001,
        Level = LogLevel.Error,
        Message = "Failed to parse OpenAPI spec: {errors}",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage OpenApiParsingFailed(ILogger<T> logger, string errors);

    [MessageLogging(
        EventId = 11003,
        Level = LogLevel.Debug,
        Message = "Parsed endpoint {endpointId} with {fieldCount} fields",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage OpenApiEndpointParsed(ILogger<T> logger, string endpointId, int fieldCount);

    [MessageLogging(
        EventId = 11004,
        Level = LogLevel.Debug,
        Message = "Excluded endpoint {endpointId} based on filter patterns",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage OpenApiEndpointExcluded(ILogger<T> logger, string endpointId);

    [MessageLogging(
        EventId = 11005,
        Level = LogLevel.Information,
        Message = "Reached maximum endpoint limit of {maxEndpoints}",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage OpenApiMaxEndpointsReached(ILogger<T> logger, int maxEndpoints);

    // OData Events: 2120-2139
    [MessageLogging(
        EventId = 11006,
        Level = LogLevel.Information,
        Message = "Starting OData schema import from: {source}",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage ODataImportStarted(ILogger<T> logger, string source);

    [MessageLogging(
        EventId = 11007,
        Level = LogLevel.Information,
        Message = "Completed OData schema import for service '{serviceName}': {entitySetCount} EntitySets imported",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage ODataImportCompleted(ILogger<T> logger, string serviceName, int entitySetCount);

    [MessageLogging(
        EventId = 70003,
        Level = LogLevel.Error,
        Message = "OData schema import failed")]
    public static partial IGenericMessage ODataImportFailed(ILogger<T> logger, Exception exception);

    [MessageLogging(
        EventId = 11008,
        Level = LogLevel.Information,
        Message = "Fetched OData $metadata from {metadataUrl} ({size} bytes)",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage ODataMetadataFetched(ILogger<T> logger, string metadataUrl, long size);

    [MessageLogging(
        EventId = 70000,
        Level = LogLevel.Error,
        Message = "Failed to fetch OData $metadata from {metadataUrl}")]
    public static partial IGenericMessage ODataMetadataFetchFailed(ILogger<T> logger, Exception exception, string metadataUrl);

    [MessageLogging(
        EventId = 91000,
        Level = LogLevel.Error,
        Message = "Failed to parse OData $metadata XML",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage ODataParsingFailed(ILogger<T> logger, Exception exception);

    [MessageLogging(
        EventId = 11009,
        Level = LogLevel.Debug,
        Message = "Parsed EntitySet {entitySetName} with {fieldCount} fields",
        TypeCode = new[] { 'R', 'E', 'S', 'T', 'I', 'M', 'P', 'O', 'R', 'T', 'E', 'R' })]
    public static partial IGenericMessage ODataEntitySetParsed(ILogger<T> logger, string entitySetName, int fieldCount);

    [MessageLogging(
        EventId = 11010,
        Level = LogLevel.Debug,
        Message = "Excluded EntitySet {entitySetName} based on filter patterns")]
    public static partial IGenericMessage ODataEntitySetExcluded(ILogger<T> logger, string entitySetName);

    [MessageLogging(
        EventId = 11011,
        Level = LogLevel.Information,
        Message = "Reached maximum EntitySet limit of {maxEntitySets}")]
    public static partial IGenericMessage ODataMaxEntitySetsReached(ILogger<T> logger, int maxEntitySets);

    [MessageLogging(
        EventId = 31000,
        Level = LogLevel.Warning,
        Message = "EntityType not found for EntitySet {entitySetName}: {entityTypeName}")]
    public static partial IGenericMessage ODataEntityTypeNotFound(ILogger<T> logger, string entitySetName, string entityTypeName);

    [MessageLogging(
        EventId = 91002,
        Level = LogLevel.Error,
        Message = "Error processing EntitySet {entitySetName}")]
    public static partial IGenericMessage ODataEntitySetError(ILogger<T> logger, Exception exception, string entitySetName);

    [MessageLogging(
        EventId = 91003,
        Level = LogLevel.Warning,
        Message = "Skipping EntitySet parse failure: {error}")]
    public static partial IGenericMessage ODataEntitySetSkipped(ILogger<T> logger, string error);
}
