using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.OData.Logging;
using Fdw.Data.OData.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.OData;

/// <summary>
/// Translates UpdateCommand to REST PUT/PATCH request with JSON body.
/// </summary>
/// <remarks>
/// <para>
/// Builds HTTP PUT requests for updating existing resources:
/// <list type="bullet">
/// <item>Method: PUT (or PATCH for partial updates)</item>
/// <item>Path: Container name + ID (e.g., "/api/Customers/123")</item>
/// <item>Body: JSON serialization of entity data</item>
/// <item>Content-Type: application/json</item>
/// </list>
/// </para>
/// <para>
/// Extracts resource ID from Filter expression or entity data primary key field.
/// </para>
/// </remarks>
[TypeOption(typeof(ODataCommandTranslators), "ODataUpdate", RestrictToCurrentCompilation = true)]
public sealed class ODataUpdateTranslator : ODataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ODataUpdateTranslator"/> class.
    /// </summary>
    public ODataUpdateTranslator()
        : base("ODataUpdate")
    {
    }

    /// <summary>
    /// Translates an UpdateCommand to a REST PUT request.
    /// </summary>
    /// <param name="command">The data command to translate.</param>
    /// <param name="container">The container with schema metadata.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the HttpRequestMessage.</returns>
    public override Task<IGenericResult<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                ODataUpdateTranslatorLog.ContainerNull(NullLogger<ODataUpdateTranslator>.Instance);
                return Task.FromResult<IGenericResult<HttpRequestMessage>>(
                    GenericResult<HttpRequestMessage>.Failure(
                        ODataResultCodes.ByName("ContainerNull")));
            }

            ODataUpdateTranslatorLog.Translating(NullLogger<ODataUpdateTranslator>.Instance, container.Name);

            // A condition on related rows would be left out of the request, and the write would reach rows it was to leave alone (FDW-8143).
            if (command is IFilterableCommand filtered && RefusedOtherResource(filtered.Filter, [], container.Name) is { } refused)
                return Task.FromResult(refused);

            // The request carries the whole resource, so an update that states only some fields is refused, never sent as if it stated none (FDW-8698).
            if (UpdateScope.WholeRecordProblem(command) is { } wholeRecord)
                return Task.FromResult(GenericResult<HttpRequestMessage>.Failure(UpdateScopeLog.Refused(NullLogger<ODataUpdateTranslator>.Instance, container.Name, wholeRecord)));

            // Get entity data from metadata
            if (command.Metadata == null || !command.Metadata.TryGetValue("Data", out var dataObj) || dataObj == null)
            {
                ODataUpdateTranslatorLog.UpdateDataRequired(
                    NullLogger<ODataUpdateTranslator>.Instance, container.Name);
                return Task.FromResult<IGenericResult<HttpRequestMessage>>(
                    GenericResult<HttpRequestMessage>.Failure(
                        ODataResultCodes.ByName("UpdateDataRequired")));
            }

            // A resource is addressed by one id. A composite primary key is refused rather than matched on its first column, which would
            // address every resource that shares that value (FDW-6309).
            if (container.PrimaryKeyFieldNames().Count > 1)
            {
                return Task.FromResult<IGenericResult<HttpRequestMessage>>(
                    GenericResult<HttpRequestMessage>.Failure(
                        ODataResultCodes.ByName("CompositePrimaryKeyNotSupported"),
                        ResultDetails.Create("Container", container.Name)));
            }

            // Extract resource ID from filter or primary key
            var resourceId = ExtractResourceId(command, container, dataObj);
            if (resourceId == null)
            {
                ODataUpdateTranslatorLog.UpdateResourceIdNotFound(
                    NullLogger<ODataUpdateTranslator>.Instance, container.Name);
                return Task.FromResult<IGenericResult<HttpRequestMessage>>(
                    GenericResult<HttpRequestMessage>.Failure(
                        ODataResultCodes.ByName("UpdateResourceIdNotFound")));
            }

            ODataUpdateTranslatorLog.ResourceIdResolved(
                NullLogger<ODataUpdateTranslator>.Instance, container.Name, resourceId.ToString() ?? string.Empty);

            // Build relative path with resource ID
            var basePath = container.Name.StartsWith('/')
                ? container.Name
                : $"/{container.Name}";
            var relativePath = $"{basePath}/{resourceId}";

            // Serialize data to JSON
            var jsonBody = System.Text.Json.JsonSerializer.Serialize(dataObj);

            // Get HTTP PUT request with JSON body
            var request = new HttpRequestMessage(HttpMethod.Put, relativePath)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };

            ODataUpdateTranslatorLog.Translated(NullLogger<ODataUpdateTranslator>.Instance, container.Name);

            return Task.FromResult<IGenericResult<HttpRequestMessage>>(
                GenericResult<HttpRequestMessage>.Success(request));
        }
        catch (Exception ex)
        {
            ODataUpdateTranslatorLog.UpdateTranslationFailed(
                NullLogger<ODataUpdateTranslator>.Instance, ex, container.Name, ex.Message);
            return Task.FromResult<IGenericResult<HttpRequestMessage>>(
                GenericResult<HttpRequestMessage>.Failure(
                    ODataResultCodes.ByName("UpdateTranslationFailed"),
                    ResultDetails.Create().With("ErrorMessage", ex.Message)));
        }
    }

    /// <summary>
    /// Extracts the resource ID from filter expression or entity primary key.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // Resource ID extraction with multiple fallback strategies (filter traversal, schema PK, reflection, common names)
    private static object? ExtractResourceId(IDataCommand command, IStorageContainer container, object data)
    {
        // Try to get ID from filter first
        if (command.Metadata?.TryGetValue("Filter", out var filterObj) == true &&
            filterObj is IFilterExpression filter &&
            filter.Root != null)
        {
            var pkFieldName = container.GetPrimaryKeyFieldName();
            var idValue = FindIdValue(filter.Root, pkFieldName);
            if (idValue != null)
            {
                return idValue;
            }
        }

        // Fall back to extracting from data object
        var dataType = data.GetType();
        var pkName = container.GetPrimaryKeyFieldName();
        var pkProperty = pkName != null ? container.Schema?.Fields?.FirstOrDefault(f => string.Equals(f.Name, pkName, StringComparison.OrdinalIgnoreCase)) : null;
        if (pkProperty != null)
        {
            var property = dataType.GetProperty(pkProperty.Name);
            if (property != null)
            {
                return property.GetValue(data);
            }
        }

        // The common ID property name, in any casing, as FindIdValue matches it.
        return dataType.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetValue(data);
    }

    /// <summary>
    /// Recursively searches for ID value in filter node tree.
    /// </summary>
    private static object? FindIdValue(IFilterNode node, string? pkFieldName)
    {
        if (node is FilterCondition condition)
        {
            // Check if this condition matches primary key or common ID field names
            if (pkFieldName != null && string.Equals(condition.PropertyName, pkFieldName, StringComparison.OrdinalIgnoreCase))
            {
                return condition.Value;
            }

            if (string.Equals(condition.PropertyName, "Id", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(condition.PropertyName, "ID", StringComparison.OrdinalIgnoreCase))
            {
                return condition.Value;
            }

            return null;
        }

        if (node is FilterGroup group)
        {
            // Search all child nodes
            foreach (var childNode in group.Nodes)
            {
                var value = FindIdValue(childNode, pkFieldName);
                if (value != null)
                {
                    return value;
                }
            }
        }

        return null;
    }
}
