using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Fdw.Collections.Attributes;
using Fdw.Data.DataStores.Rest.Logging;
using Fdw.Data.DataStores.Rest.Results;
using Fdw.Data.SchemaImporters.Abstractions;
using Fdw.Data.SchemaImporters.Abstractions.Configuration;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Data.DataStores.Rest;

/// <summary>
/// Imports schema from OData $metadata endpoints.
/// Returns a discovered <see cref="DataStoreImplementationConfiguration"/> with HttpPath rows containing
/// one Endpoint container per EntitySet.
/// </summary>
[TypeOption(typeof(SchemaImporters.Abstractions.SchemaImporters), "OData")]
[ExcludeFromCodeCoverage] // Excluded: requires HTTP connections
public sealed class ODataSchemaImporter : SchemaImporterBase<RestConfiguration, DataStoreImplementationConfiguration>
{
    /// <summary>The name a data store is given when the service describes none of its own.</summary>
    [PlatformDefault]
    private const string DefaultServiceName = "OData Service";

    private readonly IOutboundAddressPolicy? _outboundPolicy;
    private readonly ILogger<ODataSchemaImporter> _logger;

    // OData EDMX namespaces
    private static readonly XNamespace EdmxNamespace = "http://docs.oasis-open.org/odata/ns/edmx";
    private static readonly XNamespace EdmNamespaceV4 = "http://docs.oasis-open.org/odata/ns/edm";
    private static readonly XNamespace EdmNamespaceV3 = "http://schemas.microsoft.com/ado/2009/11/edm";

    /// <summary>
    /// Initializes a new instance of the <see cref="ODataSchemaImporter"/> class without a logger. The
    /// registration module initializer builds registered options through this constructor.
    /// </summary>
    public ODataSchemaImporter()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ODataSchemaImporter"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public ODataSchemaImporter(ILogger<ODataSchemaImporter>? logger)
        : this(null, logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ODataSchemaImporter"/> class that fetches an address through the outbound address policy.
    /// </summary>
    /// <param name="outboundPolicy">The platform administrator's list of addresses the host may call; an importer built without it fetches no address.</param>
    /// <param name="logger">The logger instance.</param>
    public ODataSchemaImporter(IOutboundAddressPolicy? outboundPolicy, ILogger<ODataSchemaImporter>? logger)
        : base(
            name: "OData",
            description: "Imports schema from OData $metadata endpoints",
            dataStoreType: "Rest",
            logger: logger)
    {
        _outboundPolicy = outboundPolicy;
        _logger = logger ?? NullLogger<ODataSchemaImporter>.Instance;
    }

    #region ISchemaImporter Implementation
    /// <summary>
    /// Imports schema from the specified OData service URL.
    /// </summary>
    /// <param name="source">The OData service URL.</param>
    /// <param name="options">The schema importer options.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns></returns>
    [ReturnsResultCodes(70003)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 70000)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override async Task<Result<DataStoreImplementationConfiguration>> Import(
        string source,
        SchemaImporterOptions options,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(source))
                return Failure.From(RestDataStoreResultCodes.ByName("ODataServiceUrlRequired"), _logger);

            RestImporterLogger<ODataSchemaImporter>.ODataImportStarted(_logger, source);

            var (baseUrl, metadataUrl) = NormalizeMetadataUrl(source);

            var metadataXmlResult = await FetchMetadata(metadataUrl, cancellationToken).ConfigureAwait(false);
            if (!metadataXmlResult.HasSucceeded(out var metadataXml))
                return metadataXmlResult.PassUp<DataStoreImplementationConfiguration>();

            var parseResult = ParseEdmxDocument(metadataXml!);
            if (!parseResult.HasSucceeded(out var parse))
                return parseResult.PassUp<DataStoreImplementationConfiguration>();

            var edmx = parse!;
            var namespaceResult = DetectEdmNamespace(edmx, _logger);
            if (!namespaceResult.HasSucceeded(out var namespaceResultValue))
                return namespaceResult.PassUp<DataStoreImplementationConfiguration>();

            var edmNamespace = namespaceResultValue!;
            var serviceName = edmx.Descendants(edmNamespace + "EntityContainer")
                .FirstOrDefault()?.Attribute("Name")?.Value ?? DefaultServiceName;

            var dataStore = new DataStoreImplementationConfiguration
            {
                Name = serviceName,
            };

            var entitySetsResult = ImportEntitySets(edmx, edmNamespace, baseUrl, dataStore, options);
            if (!entitySetsResult.HasSucceeded(out var entitySets))
                return entitySetsResult.PassUp<DataStoreImplementationConfiguration>();

            RestImporterLogger<ODataSchemaImporter>.ODataImportCompleted(_logger, serviceName, entitySets);

            return Result<DataStoreImplementationConfiguration>.Succeeded(dataStore);
        }
        catch (Exception ex)
        {
            return Failure.From(RestImporterLogger<ODataSchemaImporter>.ODataImportFailed(_logger, ex));
        }
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<int> ImportEntitySets(
        XDocument edmx,
        XNamespace edmNamespace,
        string baseUrl,
        DataStoreImplementationConfiguration dataStore,
        SchemaImporterOptions? options)
    {
        var totalEntitySets = 0;
        foreach (var pathResult in ParseEntitySets(edmx, edmNamespace, baseUrl, options))
        {
            if (!pathResult.HasSucceeded(out var pathResultValue))
            {
                return pathResult.PassUp<int>();
            }

            if (pathResultValue is { } path)
            {
                dataStore.Paths.Add(path);
                totalEntitySets++;
            }
            else
            {
                RestImporterLogger<ODataSchemaImporter>.ODataEntitySetSkipped(_logger, pathResult.CurrentMessage ?? string.Empty);
            }
        }

        return Result<int>.Succeeded(totalEntitySets);
    }

    private static (string BaseUrl, string MetadataUrl) NormalizeMetadataUrl(string source)
    {
        var baseUrl = source.TrimEnd('/');
        var metadataUrl = baseUrl;

        if (!metadataUrl.EndsWith("$metadata", StringComparison.OrdinalIgnoreCase))
        {
            metadataUrl += "/$metadata";
        }
        else
        {
            baseUrl = baseUrl.Substring(0, baseUrl.Length - "$metadata".Length).TrimEnd('/');
        }

        return (baseUrl, metadataUrl);
    }

    [ReturnsResultCodes(91000)]
    private Result<XDocument> ParseEdmxDocument(string metadataXml)
    {
        try
        {
            return Result<XDocument>.Succeeded(XDocument.Parse(metadataXml));
        }
        catch (Exception ex)
        {
            return Failure.From(RestImporterLogger<ODataSchemaImporter>.ODataParsingFailed(_logger, ex));
        }
    }

    /// <summary>
    /// Validates the OData service URL by checking accessibility of the $metadata endpoint.
    /// </summary>
    /// <param name="source">The OData service URL.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns></returns>
    [ReturnsResultCodeRange(20000, 20001)]
    [ReturnsResultCodes(21003, 91010)]
    public override async Task<Result<bool>> Validate(
        string source,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(source))
                return Failure.From(RestDataStoreResultCodes.ByName("ODataServiceUrlRequired"), _logger);

            // Ensure URL ends with $metadata
            var metadataUrl = source.TrimEnd('/');
            if (!metadataUrl.EndsWith("$metadata", StringComparison.OrdinalIgnoreCase))
            {
                metadataUrl += "/$metadata";
            }

            // Validate $metadata endpoint is accessible
            var client = SchemaImporterHttpClient.Create(_outboundPolicy, SchemaImporters.Abstractions.SchemaImporters.SourceCheckTimeout, metadataUrl, _logger);
            if (!client.HasSucceeded(out var clientValue))
                return client.PassUp<bool>();

            using var httpClient = clientValue!;
            var response = await httpClient.GetAsync(metadataUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

            return Result<bool>.Succeeded(response.IsSuccessStatusCode);
        }
        catch (Exception failure) when (RequestNotSentException.RefusalIn(failure) is { } refusal)
        {
            return refusal.PassUp<bool>();
        }
        catch (Exception ex)
        {
            return Failure.From(RestDataStoreResultCodes.ByName("InvalidODataSource"), _logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    #endregion

    #region EntitySet Path Creation

    private List<Result<DataPathConfiguration>> ParseEntitySets(
        XDocument edmx,
        XNamespace edmNamespace,
        string baseUrl,
        SchemaImporterOptions? options)
    {
        var results = new List<Result<DataPathConfiguration>>();

        // Find all EntitySets
        var entitySets = edmx.Descendants(edmNamespace + "EntitySet").ToList();

        // Build a lookup of EntityType definitions
        var entityTypes = edmx.Descendants(edmNamespace + "EntityType")
            .ToDictionary(
                et => et.Attribute("Name")?.Value ?? string.Empty,
                et => et,
                StringComparer.Ordinal);

        foreach (var entitySet in entitySets)
        {
            var entitySetName = entitySet.Attribute("Name")?.Value;
            var entityTypeName = entitySet.Attribute("EntityType")?.Value;

            if (string.IsNullOrEmpty(entitySetName) || string.IsNullOrEmpty(entityTypeName))
                continue;

            // Apply filters
            if (ShouldExclude(entitySetName, options))
            {
                RestImporterLogger<ODataSchemaImporter>.ODataEntitySetExcluded(_logger, entitySetName);
                continue;
            }

            // Check max containers limit
            if (options?.MaxContainers.HasValue == true && results.Count >= options.MaxContainers.Value)
            {
                RestImporterLogger<ODataSchemaImporter>.ODataMaxEntitySetsReached(_logger, options.MaxContainers.Value);
                break;
            }

            // Extract the simple type name (remove namespace prefix)
            var simpleTypeName = entityTypeName.Contains('.', StringComparison.Ordinal)
                ? entityTypeName.Substring(entityTypeName.AsSpan().LastIndexOf('.') + 1)
                : entityTypeName;

            // Find EntityType definition
            if (!entityTypes.TryGetValue(simpleTypeName, out var entityType))
            {
                RestImporterLogger<ODataSchemaImporter>.ODataEntityTypeNotFound(_logger, entitySetName, entityTypeName);
                continue;
            }

            var pathResult = CreateEntitySetPath(baseUrl, entitySetName, entityType, edmNamespace, options);
            results.Add(pathResult);
        }

        return results;
    }

    [ReturnsResultCodes(90001)]
    private Result<DataPathConfiguration> CreateEntitySetPath(
        string baseUrl,
        string entitySetName,
        XElement entityType,
        XNamespace edmNamespace,
        SchemaImporterOptions? options)
    {
        try
        {
            // 1. Build the endpoint container config with its discovered fields.
            //    OData EntitySets support CRUD operations; the container type discriminator is Endpoint.
            var container = new DataContainerConfiguration
            {
                Id = Guid.NewGuid(),
                Name = entitySetName,
                TypeId = "Endpoint",
                Format = "Json"
            };

            var ordinal = 0;
            foreach (var field in BuildFieldsFromEntityType(entityType, edmNamespace))
            {
                field.Ordinal = ordinal;
                container.Fields.Add(field);
                ordinal++;
            }

            // 2. Build the path config holding the entity-set container
            var path = new DataPathConfiguration
            {
                Id = Guid.NewGuid(),
                Name = entitySetName,
                PathValue = $"{baseUrl.TrimEnd('/')}/{entitySetName}",
                PathType = "HttpPath"
            };
            path.Containers.Add(container);

            RestImporterLogger<ODataSchemaImporter>.ODataEntitySetParsed(_logger, entitySetName, container.Fields.Count);

            return Result<DataPathConfiguration>.Succeeded(path);
        }
        catch (Exception ex)
        {
            RestImporterLogger<ODataSchemaImporter>.ODataEntitySetError(_logger, ex, entitySetName);
            return Failure.From(RestDataStoreResultCodes.ByName("ODataEntitySetPathFailed"), _logger,
                ResultDetails.Create()
                    .With("EntitySetName", entitySetName)
                    .With("ErrorMessage", ex.Message));
        }
    }

    #endregion

    #region Schema Building

    private static List<DataContainerFieldConfiguration> BuildFieldsFromEntityType(XElement entityType, XNamespace edmNamespace)
    {
        var fields = new List<DataContainerFieldConfiguration>();

        // Parse properties
        var properties = entityType.Descendants(edmNamespace + "Property").ToList();

        foreach (var property in properties)
        {
            var propertyName = property.Attribute("Name")?.Value;
            var propertyType = property.Attribute("Type")?.Value;
            var nullable = property.Attribute("Nullable")?.Value;

            if (string.IsNullOrEmpty(propertyName) || string.IsNullOrEmpty(propertyType))
                continue;

            var isNullable = string.Equals(nullable, "true", StringComparison.OrdinalIgnoreCase);

            fields.Add(new DataContainerFieldConfiguration
            {
                Id = Guid.NewGuid(),
                Name = propertyName,
                DataType = MapEdmTypeName(propertyType),
                IsNullable = isNullable
            });
        }

        return fields;
    }

    private static string MapEdmTypeName(string edmType)
    {
        var typeName = edmType.StartsWith("Edm.", StringComparison.Ordinal)
            ? edmType.Substring(4)
            : edmType;

        var converter = ODataConverters.BySourceType(typeName);
        if (converter == ODataConverters.NotFound)
            return typeof(object).Name;

        return converter.TargetClrType.Name;
    }

    #endregion

    #region Helper Methods

    [ReturnsResultCodes(70000, 21003, 91010)]
    private async Task<Result<string>> FetchMetadata(string metadataUrl, CancellationToken cancellationToken)
    {
        try
        {
            var client = SchemaImporterHttpClient.Create(_outboundPolicy, SchemaImporters.Abstractions.SchemaImporters.SourceFetchTimeout, metadataUrl, _logger);
            if (!client.HasSucceeded(out var clientValue))
                return client.PassUp<string>();

            using var httpClient = clientValue!;
            var content = await httpClient.GetStringAsync(metadataUrl, cancellationToken).ConfigureAwait(false);
            RestImporterLogger<ODataSchemaImporter>.ODataMetadataFetched(_logger, metadataUrl, content.Length);
            return Result<string>.Succeeded(content);
        }
        catch (Exception failure) when (RequestNotSentException.RefusalIn(failure) is { } refusal)
        {
            return refusal.PassUp<string>();
        }
        catch (Exception ex)
        {
            RestImporterLogger<ODataSchemaImporter>.ODataMetadataFetchFailed(_logger, ex, metadataUrl);
            return Failure.From(RestDataStoreResultCodes.ByName("ODataMetadataFetchFailed"),
                _logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    [ReturnsResultCodes(20002)]
    private static Result<XNamespace> DetectEdmNamespace(XDocument edmx, ILogger logger)
    {
        // Try v4 first
        if (edmx.Descendants(EdmNamespaceV4 + "EntityType").Any())
            return Result<XNamespace>.Succeeded(EdmNamespaceV4);

        // Then v3
        if (edmx.Descendants(EdmNamespaceV3 + "EntityType").Any())
            return Result<XNamespace>.Succeeded(EdmNamespaceV3);

        // No EntityType in either namespace: there is no schema to import
        return Failure.From(RestDataStoreResultCodes.ByName("ODataNoEntityTypes"), logger);
    }

    private static bool ShouldExclude(string containerName, SchemaImporterOptions? options)
    {
        // Check include schemas (treat as include patterns for OData)
        if (options?.IncludeSchemas != null && options.IncludeSchemas.Count > 0)
        {
            var matches = options.IncludeSchemas.Any(pattern =>
                containerName.Contains(pattern, StringComparison.OrdinalIgnoreCase));
            if (!matches)
                return true;
        }

        // Check exclude schemas (treat as exclude patterns for OData)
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
