using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.DataStores.Rest.Logging;
using Fdw.Data.DataStores.Rest.Results;
using Fdw.Data.JsonSchema;
using Fdw.Data.SchemaImporters.Abstractions;
using Fdw.Data.SchemaImporters.Abstractions.Configuration;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.OpenApi.Models;
using Microsoft.OpenApi.Readers;
using Fdw.Conventions;

namespace Fdw.Data.DataStores.Rest;

/// <summary>
/// Imports schema from OpenAPI 3.0/Swagger 2.0 specifications.
/// Returns a discovered <see cref="DataStoreImplementationConfiguration"/> with HttpPath rows containing
/// one Endpoint container per operation.
/// </summary>
[TypeOption(typeof(SchemaImporters.Abstractions.SchemaImporters), "OpenApi")]
[ExcludeFromCodeCoverage] // Excluded: requires HTTP connections
public sealed class RestOpenApiSchemaImporter : SchemaImporterBase<RestConfiguration, DataStoreImplementationConfiguration>
{
    /// <summary>The name a data store is given when the document describes none of its own.</summary>
    [PlatformDefault]
    private const string DefaultStoreName = "OpenAPI DataStore";

    private readonly IOutboundAddressPolicy? _outboundPolicy;
    private readonly ILogger<RestOpenApiSchemaImporter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestOpenApiSchemaImporter"/> class without a logger. The
    /// registration module initializer builds registered options through this constructor.
    /// </summary>
    public RestOpenApiSchemaImporter()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RestOpenApiSchemaImporter"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public RestOpenApiSchemaImporter(ILogger<RestOpenApiSchemaImporter>? logger)
        : this(null, logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RestOpenApiSchemaImporter"/> class that fetches an http address through the outbound address policy.
    /// </summary>
    /// <param name="outboundPolicy">The platform administrator's list of addresses the host may call; an importer built without it fetches no http address.</param>
    /// <param name="logger">The logger instance.</param>
    public RestOpenApiSchemaImporter(IOutboundAddressPolicy? outboundPolicy, ILogger<RestOpenApiSchemaImporter>? logger)
        : base(
            name: "OpenApi",
            description: "Imports schema from OpenAPI 3.0/Swagger specifications",
            dataStoreType: "Rest",
            logger: logger)
    {
        _outboundPolicy = outboundPolicy;
        _logger = logger ?? NullLogger<RestOpenApiSchemaImporter>.Instance;
    }

    #region ISchemaImporter Implementation

    /// <summary>
    /// Imports schema from an OpenAPI specification.
    /// </summary>
    /// <param name="source">The source URL or file path to the OpenAPI specification.</param>
    /// <param name="options">The import options; the caller states them.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the discovered DataStore configuration or failure information.</returns>
    [ReturnsResultCodeRange(20000, 30000)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(71000, 71001)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override async Task<Result<DataStoreImplementationConfiguration>> Import(
        string source,
        SchemaImporterOptions options,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(source))
                return Failure.From(RestDataStoreResultCodes.ByName("OpenApiSpecRequired"), _logger);

            RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiImportStarted(_logger, source);

            var specContentResult = await FetchSpec(source, cancellationToken).ConfigureAwait(false);
            if (!specContentResult.HasSucceeded(out var specContent))
                return specContentResult.PassUp<DataStoreImplementationConfiguration>();

            var parseResult = ParseOpenApiSpec(specContent!);
            if (!parseResult.HasSucceeded(out var parse))
                return parseResult.PassUp<DataStoreImplementationConfiguration>();

            var openApiDocument = parse!;
            var baseUrl = openApiDocument.Servers?.FirstOrDefault()?.Url is { } serverUrl ? serverUrl : source;
            var storeName = openApiDocument.Info?.Title ?? DefaultStoreName;

            var dataStore = new DataStoreImplementationConfiguration
            {
                Name = storeName,
            };

            var endpointsResult = ImportEndpoints(openApiDocument, baseUrl, dataStore, options);
            if (!endpointsResult.HasSucceeded(out var endpoints))
                return endpointsResult.PassUp<DataStoreImplementationConfiguration>();

            RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiImportCompleted(_logger, storeName, endpoints);

            return Result<DataStoreImplementationConfiguration>.Succeeded(dataStore);
        }
        catch (Exception ex)
        {
            return Failure.From(RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiImportFailed(_logger, ex));
        }
    }

    [ReturnsResultCodes(91001)]
    private Result<OpenApiDocument> ParseOpenApiSpec(string specContent)
    {
        var reader = new OpenApiStringReader();
        var document = reader.Read(specContent, out var diagnostic);

        if (diagnostic.Errors.Count > 0)
        {
            var errors = string.Join("; ", diagnostic.Errors.Select(e => e.Message));
            return Failure.From(RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiParsingFailed(_logger, errors));
        }

        return Result<OpenApiDocument>.Succeeded(document);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<int> ImportEndpoints(
        OpenApiDocument document,
        string baseUrl,
        DataStoreImplementationConfiguration dataStore,
        SchemaImporterOptions? options)
    {
        var totalEndpoints = 0;

        foreach (var pathItem in document.Paths)
        {
            foreach (var operation in pathItem.Value.Operations)
            {
                var method = operation.Key.ToString().ToUpperInvariant();
                var pathTemplate = pathItem.Key;
                var containerId = $"{method} {pathTemplate}";

                if (ShouldExclude(containerId, options))
                {
                    RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiEndpointExcluded(_logger, containerId);
                    continue;
                }

                if (options?.MaxContainers.HasValue == true && totalEndpoints >= options.MaxContainers.Value)
                {
                    RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiMaxEndpointsReached(_logger, options.MaxContainers.Value);
                    break;
                }

                var pathResult = CreateEndpointPath(baseUrl, pathTemplate, operation.Key, operation.Value, options);
                if (!pathResult.HasSucceeded(out var path))
                    return pathResult.PassUp<int>();

                dataStore.Paths.Add(path!);
                totalEndpoints++;
            }
        }

        return Result<int>.Succeeded(totalEndpoints);
    }

    /// <summary>
    /// Validates an OpenAPI specification source.
    /// </summary>
    /// <param name="source">The source URL or file path to validate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result indicating whether the source is valid.</returns>
    [ReturnsResultCodeRange(21000, 21001)]
    [ReturnsResultCodes(21003, 91010)]
    public override async Task<Result<bool>> Validate(
        string source,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(source))
                return Failure.From(RestDataStoreResultCodes.ByName("OpenApiSpecRequired"), _logger);

            // Check if URL or file path
            if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (string.Equals(uri.Scheme, "http", StringComparison.Ordinal) || string.Equals(uri.Scheme, "https", StringComparison.Ordinal)))
            {
                // Validate HTTP URL is accessible
                var client = SchemaImporterHttpClient.Create(_outboundPolicy, SchemaImporters.Abstractions.SchemaImporters.SourceCheckTimeout, source, _logger);
                if (!client.HasSucceeded(out var clientValue))
                    return client.PassUp<bool>();

                using var httpClient = clientValue!;
                var response = await httpClient.SendAsync(
                    new HttpRequestMessage(HttpMethod.Head, source),
                    cancellationToken).ConfigureAwait(false);

                return Result<bool>.Succeeded(response.IsSuccessStatusCode);
            }
            else
            {
                // Validate file path exists
                var exists = File.Exists(source);
                return Result<bool>.Succeeded(exists);
            }
        }
        catch (Exception failure) when (RequestNotSentException.RefusalIn(failure) is { } refusal)
        {
            return refusal.PassUp<bool>();
        }
        catch (Exception ex)
        {
            return Failure.From(RestDataStoreResultCodes.ByName("InvalidOpenApiSource"), _logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    #endregion

    #region Endpoint Path Creation

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<DataPathConfiguration> CreateEndpointPath(
        string baseUrl,
        string pathTemplate,
        OperationType operationType,
        OpenApiOperation operation,
        SchemaImporterOptions? options)
    {
        try
        {
            var method = operationType.ToString().ToUpperInvariant();
            var operationId = operation.OperationId is { } declaredId ? declaredId : $"{method}_{pathTemplate.Replace("/", "_", StringComparison.Ordinal)}";

            // 1. Build the endpoint container config with its discovered fields
            var container = new DataContainerConfiguration
            {
                Id = Guid.NewGuid(),
                Name = operationId,
                TypeId = "Endpoint",
                Format = DetermineFormatFromOperation(operation)
            };

            foreach (var fieldResult in BuildFieldsFromOperation(operation, $"{method} {pathTemplate}"))
            {
                if (!fieldResult.HasSucceeded(out var fieldResultValue))
                    return fieldResult.PassUp<DataPathConfiguration>();

                fieldResultValue!.Ordinal = container.Fields.Count;
                container.Fields.Add(fieldResultValue);
            }

            // 2. Build the path config that holds the endpoint container
            var path = new DataPathConfiguration
            {
                Id = Guid.NewGuid(),
                Name = operationId,
                PathValue = $"{baseUrl.TrimEnd('/')}{pathTemplate}",
                PathType = "HttpPath",
                SourceDescription = string.IsNullOrEmpty(operation.Summary) ? operation.Description : operation.Summary
            };
            path.Containers.Add(container);

            RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiEndpointParsed(_logger, $"{method} {pathTemplate}", container.Fields.Count);

            return Result<DataPathConfiguration>.Succeeded(path);
        }
        catch (Exception ex)
        {
            var method = operationType.ToString().ToUpperInvariant();
            return Failure.From(RestDataStoreResultCodes.ByName("OpenApiEndpointPathFailed"), _logger, ResultDetails.Create()
                    .With("Method", method)
                    .With("PathTemplate", pathTemplate)
                    .With("ErrorMessage", ex.Message));
        }
    }

    #endregion

    #region Schema Building

    private IEnumerable<Result<DataContainerFieldConfiguration>> BuildFieldsFromOperation(
        OpenApiOperation operation,
        string endpoint)
    {
        // Request body fields
        if (operation.RequestBody != null)
        {
            foreach (var content in operation.RequestBody.Content.Where(c => c.Value.Schema != null))
            {
                foreach (var field in ParseSchema(content.Value.Schema, "Request", $"{endpoint} request body"))
                    yield return field;
            }
        }

        // Response fields (200 OK response)
        if (operation.Responses.TryGetValue("200", out var successResponse))
        {
            foreach (var content in successResponse.Content.Where(c => c.Value.Schema != null))
            {
                foreach (var field in ParseSchema(content.Value.Schema, "Response", $"{endpoint} 200 response"))
                    yield return field;
            }
        }

        // Path parameters, then query parameters
        foreach (var param in operation.Parameters.Where(p => p.In == ParameterLocation.Path))
            yield return CreateFieldFromParameter(param, $"{endpoint} path parameter");

        foreach (var param in operation.Parameters.Where(p => p.In == ParameterLocation.Query))
            yield return CreateFieldFromParameter(param, $"{endpoint} query parameter");
    }

    private IEnumerable<Result<DataContainerFieldConfiguration>> ParseSchema(
        OpenApiSchema schema,
        string prefix,
        string location)
    {
        if (string.Equals(schema.Type, "object", StringComparison.Ordinal) && schema.Properties != null)
        {
            foreach (var prop in schema.Properties)
            {
                yield return CreateField(
                    $"{prefix}.{prop.Key}",
                    location,
                    prop.Value.Type,
                    prop.Value.Format,
                    !(schema.Required is { } required && required.Contains(prop.Key)),
                    prop.Value.Description);
            }
        }
        else if (string.Equals(schema.Type, "array", StringComparison.Ordinal) && schema.Items != null)
        {
            // For arrays, parse the items schema
            foreach (var field in ParseSchema(schema.Items, prefix, location))
                yield return field;
        }
    }

    [ReturnsResultCodes(21002, 91010)]
    private Result<DataContainerFieldConfiguration> CreateFieldFromParameter(
        OpenApiParameter param,
        string location)
    {
        return CreateField(param.Name, location, param.Schema?.Type, param.Schema?.Format, !param.Required, param.Description);
    }

    [ReturnsResultCodes(21002, 91010)]
    private Result<DataContainerFieldConfiguration> CreateField(
        string name,
        string location,
        string? jsonType,
        string? format,
        bool isNullable,
        string? description)
    {
        var dataType = MapJsonSchemaType(name, location, jsonType, format);
        if (!dataType.HasSucceeded(out var dataTypeValue))
            return dataType.PassUp<DataContainerFieldConfiguration>();

        return Result<DataContainerFieldConfiguration>.Succeeded(new DataContainerFieldConfiguration
        {
            Id = Guid.NewGuid(),
            Name = name,
            DataType = dataTypeValue!.Name,
            IsNullable = isNullable,
            Description = description
        });
    }

    [ReturnsResultCodes(21002)]
    private Result<Type> MapJsonSchemaType(string field, string location, string? jsonType, string? format)
    {
        if (string.IsNullOrEmpty(jsonType))
            return FieldTypeUnknown(field, location, "(no type declared)");

        // Build composite key: type+format (e.g., "integer+int64", "string+date-time")
        var sourceTypeName = jsonType.ToLowerInvariant();
        var compositeKey = string.IsNullOrEmpty(format)
            ? sourceTypeName
            : $"{sourceTypeName}+{format.ToLowerInvariant()}";

        // Look up converter using JsonSchemaConverters
        var converter = JsonSchemaConverters.BySourceType(compositeKey);

        // If not found with format, try without format
        if (converter == JsonSchemaConverters.NotFound && !string.IsNullOrEmpty(format))
        {
            converter = JsonSchemaConverters.BySourceType(sourceTypeName);
        }

        return converter == JsonSchemaConverters.NotFound
            ? FieldTypeUnknown(field, location, compositeKey)
            : Result<Type>.Succeeded(converter.TargetClrType);
    }

    [ReturnsResultCodes(21002)]
    private Result<Type> FieldTypeUnknown(string field, string location, string sourceType)
    {
        return Failure.From(RestDataStoreResultCodes.ByName("OpenApiFieldTypeUnknown"), _logger,
            ResultDetails.Create()
                .With("Field", field)
                .With("Location", location)
                .With("SourceType", sourceType));
    }

    #endregion

    #region Format Detection

    private static string DetermineFormatFromOperation(OpenApiOperation operation)
    {
        // Check response content types
        if (operation.Responses.TryGetValue("200", out var successResponse))
        {
            foreach (var contentType in successResponse.Content.Keys)
            {
                if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
                    return "Json";
                if (contentType.Contains("xml", StringComparison.OrdinalIgnoreCase))
                    return "Xml";
            }
        }

        // Check request body content types
        if (operation.RequestBody != null)
        {
            foreach (var contentType in operation.RequestBody.Content.Keys)
            {
                if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
                    return "Json";
                if (contentType.Contains("xml", StringComparison.OrdinalIgnoreCase))
                    return "Xml";
            }
        }

        // Default to JSON
        return "Json";
    }

    #endregion

    #region Helper Methods

    [ReturnsResultCodes(30000, 71001, 21003, 91010)]
    private async Task<Result<string>> FetchSpec(string source, CancellationToken cancellationToken)
    {
        try
        {
            // Check if URL or file path
            if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (string.Equals(uri.Scheme, "http", StringComparison.Ordinal) || string.Equals(uri.Scheme, "https", StringComparison.Ordinal)))
            {
                // Fetch from HTTP
                var client = SchemaImporterHttpClient.Create(_outboundPolicy, SchemaImporters.Abstractions.SchemaImporters.SourceFetchTimeout, source, _logger);
                if (!client.HasSucceeded(out var clientValue))
                    return client.PassUp<string>();

                using var httpClient = clientValue!;
                var content = await httpClient.GetStringAsync(source, cancellationToken).ConfigureAwait(false);
                RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiFetched(_logger, source, content.Length);
                return Result<string>.Succeeded(content);
            }
            else
            {
                // Read from file
                if (!File.Exists(source))
                    return Failure.From(RestDataStoreResultCodes.ByName("OpenApiFileNotFound"), _logger, ResultDetails.Create().With("FilePath", source));

                var content = await File.ReadAllTextAsync(source, cancellationToken).ConfigureAwait(false);
                RestImporterLogger<RestOpenApiSchemaImporter>.OpenApiFetched(_logger, source, content.Length);
                return Result<string>.Succeeded(content);
            }
        }
        catch (Exception failure) when (RequestNotSentException.RefusalIn(failure) is { } refusal)
        {
            return refusal.PassUp<string>();
        }
        catch (Exception ex)
        {
            return Failure.From(RestDataStoreResultCodes.ByName("OpenApiSpecFetchFailed"), _logger, ResultDetails.Create()
                    .With("Source", source)
                    .With("ErrorMessage", ex.Message));
        }
    }

    private static bool ShouldExclude(string containerName, SchemaImporterOptions? options)
    {
        // Check include schemas (treat as include patterns for REST)
        if (options?.IncludeSchemas != null && options.IncludeSchemas.Count > 0)
        {
            var matches = options.IncludeSchemas.Any(pattern =>
                containerName.Contains(pattern, StringComparison.OrdinalIgnoreCase));
            if (!matches)
                return true;
        }

        // Check exclude schemas (treat as exclude patterns for REST)
        if (options?.ExcludeSchemas != null && options.ExcludeSchemas.Count > 0)
        {
            var matches = options.ExcludeSchemas.Any(pattern =>
                containerName.Contains(pattern, StringComparison.OrdinalIgnoreCase));
            if (matches)
                return true;
        }

        return false;
    }

    #endregion
}
