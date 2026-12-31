using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.OData.Logging;
using Fdw.Data.OData.Results;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.OData;

/// <summary>
/// Translates QueryCommand to REST GET request with OData query parameters.
/// </summary>
/// <remarks>
/// <para>
/// Builds HTTP GET requests with OData query conventions:
/// <list type="bullet">
/// <item>$filter - WHERE clause equivalent (e.g., "Name eq 'Acme' and IsActive eq true")</item>
/// <item>$select - SELECT clause equivalent (e.g., "Name,IsActive,CreatedDate")</item>
/// <item>$orderby - ORDER BY equivalent (e.g., "Name asc, CreatedDate desc")</item>
/// <item>$top - TAKE/LIMIT equivalent (e.g., "50")</item>
/// <item>$skip - SKIP/OFFSET equivalent (e.g., "100")</item>
/// </list>
/// </para>
/// <para>
/// Uses FilterOperator.ODataOperator properties to avoid switch statements - each operator
/// knows its OData representation (eq, ne, gt, lt, contains, etc.).
/// </para>
/// </remarks>
[TypeOption(typeof(ODataCommandTranslators), "ODataQuery", RestrictToCurrentCompilation = true)]
public sealed class ODataQueryTranslator : ODataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ODataQueryTranslator"/> class.
    /// </summary>
    public ODataQueryTranslator()
        : base("ODataQuery")
    {
    }

    /// <summary>
    /// Translates a QueryCommand to a REST GET request with OData parameters.
    /// </summary>
    /// <param name="command">The data command to translate.</param>
    /// <param name="container">The container with schema metadata.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the HttpRequestMessage.</returns>
    [ConventionOverride(MaxCyclomaticComplexity = 35)]  // Why 35: was 25; one log call per failure path took it to 28.
    [ReturnsResultCodes(20000, 91002, 21005, 62040, 91010)]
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

            ODataQueryTranslatorLog<ODataQueryTranslator>.Translating(logger.ForOwner<ODataQueryTranslator>(), container.Name);

            // A claim (FDW-9487) needs a query that holds the rows it reads until its unit ends, which this kind does not have: refused, never read plainly.
            var claim = QueryClaims.Refused(command, container.Name, "OData", logger.ForOwner<ODataQueryTranslator>());
            if (claim.IsFailure || claim.IsCancelled)
                return Task.FromResult(claim.PassUp<HttpRequestMessage>());

            if (command is IQueryCommand read && RefusedOtherResource(read.Filter, read.Joins, container.Name, logger) is { IsSuccess: false } refused)
                return Task.FromResult(refused.PassUp<HttpRequestMessage>());

            // Get QueryCommand-specific properties via metadata
            var filter = command.Metadata?.TryGetValue("Filter", out var filterObj) == true
                ? filterObj as IFilterExpression
                : null;

            var projection = command.Metadata?.TryGetValue("Projection", out var projectionObj) == true
                ? projectionObj as IProjectionExpression
                : null;

            var ordering = command.Metadata?.TryGetValue("Ordering", out var orderingObj) == true
                ? orderingObj as IOrderingExpression
                : null;

            var paging = command.Metadata?.TryGetValue("Paging", out var pagingObj) == true
                ? pagingObj as IPagingExpression
                : null;

            // Build query parameters dictionary
            var queryParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // Add $filter parameter
            if (filter?.Root != null)
            {
                queryParams["$filter"] = BuildODataFilter(filter);
            }

            // Add $select parameter
            if (projection?.PropertyNames?.Count > 0)
            {
                queryParams["$select"] = BuildODataSelect(projection);
            }

            // Add $orderby parameter
            if (ordering?.OrderedFields?.Count > 0)
            {
                queryParams["$orderby"] = BuildODataOrderBy(ordering);
            }

            // Add $top and $skip parameters
            if (paging != null)
            {
                AddODataPaging(paging, queryParams);
            }

            // Build relative path from container name (e.g., "/api/Customers")
            var relativePath = container.Name.AsSpan().StartsWith('/')
                ? container.Name
                : $"/{container.Name}";

            // Build query string
            var queryString = string.Empty;
            if (queryParams.Count > 0)
            {
                queryString = "?" + string.Join("&", queryParams.Select(kvp => $"{kvp.Key}={Uri.EscapeDataString(kvp.Value)}"));
            }

            // Get HTTP GET request
            var request = new HttpRequestMessage(HttpMethod.Get, relativePath + queryString);

            ODataQueryTranslatorLog<ODataQueryTranslator>.Translated(
                logger.ForOwner<ODataQueryTranslator>(), container.Name, relativePath + queryString);

            return Task.FromResult<Result<HttpRequestMessage>>(
                Result<HttpRequestMessage>.Succeeded(request));
        }
        catch (Exception ex)
        {
            ODataQueryTranslatorLog<ODataQueryTranslator>.QueryTranslationFailed(
                logger.ForOwner<ODataQueryTranslator>(), ex, container.Name, ex.Message);
            return Task.FromResult<Result<HttpRequestMessage>>(
                Failure.From(ODataResultCodes.ByName("QueryTranslationFailed"), logger, ResultDetails.Create().With("ErrorMessage", ex.Message)));
        }
    }
}
