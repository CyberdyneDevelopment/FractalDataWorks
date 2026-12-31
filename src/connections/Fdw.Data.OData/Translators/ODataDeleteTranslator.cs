using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.OData.Logging;
using Fdw.Data.OData.Results;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.OData;

/// <summary>
/// Translates DeleteCommand to REST DELETE request.
/// </summary>
/// <remarks>
/// <para>
/// Builds HTTP DELETE requests for removing resources:
/// <list type="bullet">
/// <item>Method: DELETE</item>
/// <item>Path: Container name + ID (e.g., "/api/Customers/123")</item>
/// </list>
/// </para>
/// <para>
/// ALWAYS requires a resource ID from Filter expression for safety.
/// Does not support bulk deletes - each DELETE targets a specific resource.
/// </para>
/// </remarks>
[TypeOption(typeof(ODataCommandTranslators), "ODataDelete", RestrictToCurrentCompilation = true)]
public sealed class ODataDeleteTranslator : ODataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ODataDeleteTranslator"/> class.
    /// </summary>
    public ODataDeleteTranslator()
        : base("ODataDelete")
    {
    }

    /// <summary>
    /// Translates a DeleteCommand to a REST DELETE request.
    /// </summary>
    /// <param name="command">The data command to translate.</param>
    /// <param name="container">The container with schema metadata.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the HttpRequestMessage.</returns>
    [ReturnsResultCodes(21000, 21006, 91000, 21004, 21005, 91010)]
    [ReturnsResultCodeRange(20000, 20001)]
    public override Task<Result<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult<Result<HttpRequestMessage>>(
                    Failure.From(ODataResultCodes.ByName("ContainerNull"), logger));
            }

            ODataDeleteTranslatorLog<ODataDeleteTranslator>.Translating(logger.ForOwner<ODataDeleteTranslator>(), container.Name);

            // A condition on related rows would be left out of the request, and the write would reach rows it was to leave alone (FDW-8143).
            if (command is IFilterableCommand filtered && RefusedOtherResource(filtered.Filter, [], container.Name, logger) is { IsSuccess: false } refused)
                return Task.FromResult(refused.PassUp<HttpRequestMessage>());

            // Get filter from metadata (REQUIRED for safety)
            if (command.Metadata == null || !command.Metadata.TryGetValue("Filter", out var filterObj))
            {
                ODataDeleteTranslatorLog<ODataDeleteTranslator>.DeleteFilterRequired(
                    logger.ForOwner<ODataDeleteTranslator>(), container.Name);
                return Task.FromResult<Result<HttpRequestMessage>>(
                    Failure.From(ODataResultCodes.ByName("DeleteFilterRequired"), logger));
            }

            var filter = filterObj as IFilterExpression;
            if (filter == null || filter.Root == null)
            {
                ODataDeleteTranslatorLog<ODataDeleteTranslator>.DeleteFilterInvalid(
                    logger.ForOwner<ODataDeleteTranslator>(), container.Name);
                return Task.FromResult<Result<HttpRequestMessage>>(
                    Failure.From(ODataResultCodes.ByName("DeleteFilterInvalid"), logger));
            }

            // A resource is addressed by one id. A composite primary key is refused rather than matched on its first column, which would
            // address every resource that shares that value (FDW-6309).
            if (container.PrimaryKeyFieldNames().Count > 1)
            {
                return Task.FromResult<Result<HttpRequestMessage>>(
                    Failure.From(ODataResultCodes.ByName("CompositePrimaryKeyNotSupported"), logger, ResultDetails.Create("Container", container.Name)));
            }

            if (!SelectsOneByKey(WriteFilters(command), container.GetPrimaryKeyFieldName(), out var resourceId))
            {
                return Task.FromResult<Result<HttpRequestMessage>>(
                    Failure.From(ODataResultCodes.ByName("WriteFilterNotOneKeyEquality"), logger, ResultDetails.Create("ContainerName", container.Name)));
            }

            // Build relative path with resource ID
            var basePath = container.Name.AsSpan().StartsWith('/')
                ? container.Name
                : $"/{container.Name}";
            var relativePath = $"{basePath}/{resourceId}";

            // Get HTTP DELETE request
            var request = new HttpRequestMessage(HttpMethod.Delete, relativePath);

            ODataDeleteTranslatorLog<ODataDeleteTranslator>.Translated(logger.ForOwner<ODataDeleteTranslator>(), container.Name);

            return Task.FromResult<Result<HttpRequestMessage>>(
                Result<HttpRequestMessage>.Succeeded(request));
        }
        catch (Exception ex)
        {
            ODataDeleteTranslatorLog<ODataDeleteTranslator>.DeleteTranslationFailed(
                logger.ForOwner<ODataDeleteTranslator>(), ex, container.Name, ex.Message);
            return Task.FromResult<Result<HttpRequestMessage>>(
                Failure.From(ODataResultCodes.ByName("DeleteTranslationFailed"), logger, ResultDetails.Create().With("ErrorMessage", ex.Message)));
        }
    }
}
