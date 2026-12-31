using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.Http.Operations;
using Fdw.Data.Http.Paths;
using Fdw.Data.Http.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Http.Containers;

/// <summary>
/// Represents a REST API endpoint container.
/// ContainerType: Endpoint, Format: Json/Xml/Protobuf (from OpenAPI or Accept header)
/// </summary>
/// <remarks>
/// Why (Stage 3): the shared <c>ContainerBase</c> was deleted by the foundational redesign (the
/// uniform <see cref="DataContainer"/> base replaces it for runtime nodes). <c>EndpointContainer</c>
/// is constructed only by the legacy REST schema importers (<c>RestOpenApiSchemaImporter</c> /
/// <c>ODataSchemaImporter</c>) from an already-materialised <see cref="IContainerSchema"/>, not from
/// <see cref="IDataField"/> child nodes, so it stays a plain <see cref="IStorageContainer"/> rather
/// than being forced into the field-children <see cref="IDataContainer"/> model. The few
/// <c>ContainerBase</c> members it relied on are inlined here.
/// </remarks>
[ExcludeFromCodeCoverage] // Excluded: requires HTTP connections
public sealed class EndpointContainer : IStorageContainer
{
    /// <summary>
    /// Metadata key: JSONPath-style selector to the array of row objects.
    /// Example: "features" or "$.features". Absent = rows at JSON root.
    /// </summary>
    public const string RecordSelectorKey = "RecordSelector";

    /// <summary>
    /// Metadata key: whether to flatten nested JSON objects into dot-notation fields.
    /// Value type: bool.
    /// </summary>
    public const string FlattenNestedObjectsKey = "FlattenNestedObjects";

    /// <summary>
    /// Metadata key: separator character for flattened field names.
    /// Value type: string.
    /// </summary>
    public const string FlattenSeparatorKey = "FlattenSeparator";

    /// <summary>
    /// Builds an endpoint container whose container type is the Endpoint option registered in <see cref="ContainerTypes"/>.
    /// </summary>
    /// <param name="name">The endpoint name.</param>
    /// <param name="path">The HTTP path to the endpoint.</param>
    /// <param name="schema">The container schema with field definitions.</param>
    /// <param name="format">The data format (required - Json, Xml, etc.).</param>
    /// <param name="httpMethods">The HTTP methods supported by this endpoint (e.g., ["GET", "POST"]).</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="recordSelector">
    /// Optional JSONPath-style path to the array of row objects (e.g. "features" or "$.features").
    /// Null means rows are at the JSON root.
    /// </param>
    /// <param name="flattenNestedObjects">
    /// When true, nested JSON objects are flattened into dot-notation fields; null takes the container type's default.
    /// Corresponds to <see cref="FlattenNestedObjectsKey"/> metadata entry.
    /// </param>
    /// <param name="flattenSeparator">
    /// Separator character for flattened field names; null takes the container type's default.
    /// Corresponds to <see cref="FlattenSeparatorKey"/> metadata entry.
    /// </param>
    /// <returns>
    /// The container, or a failure carrying <c>EndpointContainerTypeNotRegistered</c> when ContainerTypes holds no Endpoint option: a
    /// container is never built with the NotFound sentinel as its type.
    /// </returns>
    [ReturnsResultCodes(60001)]
    public static Result<EndpointContainer> Create(
        string name,
        HttpPath path,
        IContainerSchema schema,
        IFormatType format,
        string[] httpMethods,
        ILogger logger,
        string? recordSelector = null,
        bool? flattenNestedObjects = null,
        string? flattenSeparator = null)
    {
        return ContainerTypes.ByName("Endpoint") is EndpointContainerType containerType
            ? Result<EndpointContainer>.Succeeded(new EndpointContainer(
                name, path, schema, format, httpMethods, containerType, recordSelector,
                flattenNestedObjects ?? containerType.DefaultFlattenNestedObjects,
                flattenSeparator ?? containerType.DefaultFlattenSeparator))
            : Failure.From(DataHttpResultCodes.ByName("EndpointContainerTypeNotRegistered"), logger, ResultDetails.Create().With("ContainerName", name));
    }

    private EndpointContainer(
        string name,
        HttpPath path,
        IContainerSchema schema,
        IFormatType format,
        string[] httpMethods,
        IContainerType containerType,
        string? recordSelector,
        bool flattenNestedObjects,
        string flattenSeparator)
    {
        Name = name;
        Path = path;
        Schema = schema;
        Format = format;
        HttpMethods = httpMethods;
        ContainerType = containerType;
        SupportedOperations = MapHttpMethodsToOperations(httpMethods);

        var meta = new Dictionary<string, object>(StringComparer.Ordinal);
        if (recordSelector is not null)
            meta[RecordSelectorKey] = recordSelector;
        meta[FlattenNestedObjectsKey] = flattenNestedObjects;
        meta[FlattenSeparatorKey] = flattenSeparator;
        Metadata = meta;
    }

    /// <summary>
    /// Gets the HTTP methods supported by this endpoint.
    /// </summary>
    public string[] HttpMethods { get; }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public IContainerType ContainerType { get; }

    /// <inheritdoc/>
    public IFormatType Format { get; }

    /// <inheritdoc/>
    public IPath Path { get; }

    /// <inheritdoc/>
    public IContainerSchema Schema { get; }

    /// <inheritdoc/>
    public string[] SupportedOperations { get; }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object> Metadata { get; }

    /// <summary>
    /// Gets the keys of this endpoint: none. An HTTP endpoint is addressed by its path and states no primary or foreign key
    /// in this model, so an empty list here is a statement, not a missing answer.
    /// </summary>
    public IReadOnlyList<IContainerKey> Keys => [];

    private static string[] MapHttpMethodsToOperations(string[] methods)
    {
        var operations = new List<string>();
        foreach (var method in methods.Select(m => m.ToUpperInvariant()))
        {
            var found = EndpointMethodOperations.ByMethod(method);
            if (!ReferenceEquals(found, EndpointMethodOperations.NotFound))
                operations.Add(found.Operation);
        }
        return operations.Distinct(StringComparer.Ordinal).ToArray();
    }
}
