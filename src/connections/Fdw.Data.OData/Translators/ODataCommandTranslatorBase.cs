using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.OData.FilterNodes;
using Fdw.Data.OData.Logging;
using Fdw.Data.OData.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.OData;

/// <summary>
/// Base class for REST/OData data command translators.
/// Returns HttpRequestMessage objects with proper OData query conventions.
/// </summary>
/// <remarks>
/// <para>
/// This base provides common REST/OData translation utilities for all REST command translators.
/// Each translator (Query, Insert, Update, Delete) inherits from this base and implements
/// domain-specific translation logic for RESTful HTTP operations.
/// </para>
/// <para>
/// REST translators convert DataCommands to HttpRequestMessage with OData query conventions:
/// <list type="bullet">
/// <item>Query → GET with $filter, $orderby, $top, $skip</item>
/// <item>Insert → POST with JSON body</item>
/// <item>Update → PUT/PATCH with JSON body</item>
/// <item>Delete → DELETE</item>
/// </list>
/// </para>
/// </remarks>
public abstract class ODataCommandTranslatorBase : DataCommandTranslatorBase<HttpRequestMessage>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ODataCommandTranslatorBase"/> class.
    /// ID is auto-calculated from name using FNV-1a hash.
    /// </summary>
    /// <param name="name">Name of the translator (must match TypeOption attribute).</param>
    protected ODataCommandTranslatorBase(string name)
        : base(name, "Rest")
    {
    }

    /// <summary>
    /// The refusal of a command whose conditions or joins read another resource: one request addresses one resource, so the condition or the join would be
    /// left out, and a read would answer rows, or a write reach rows, it was to leave alone (FDW-8143).
    /// </summary>
    /// <param name="filter">The command's conditions.</param>
    /// <param name="joins">The command's joins.</param>
    /// <param name="containerName">The resource the command is of.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The refusal, or <see langword="null"/> when the command reads its own resource only.</returns>
    private protected static IGenericResult<HttpRequestMessage>? RefusedOtherResource(
        IFilterExpression? filter, IReadOnlyList<IJoinExpression> joins, string containerName,
        ILogger logger) =>
        OtherContainerReads.First(filter, joins) is { } other
            ? GenericResult<HttpRequestMessage>.Failure(
                ODataResultCodes.ByName("UnsupportedRelatedRead"), logger, ResultDetails.Create("ContainerName", containerName, "RelatedContainer", other))
            : null;

    // The filters a write states, in its metadata and on the command itself. A filter with no root states no condition.
    private protected static List<object> WriteFilters(IDataCommand command)
    {
        List<object> filters = [];
        if (command.Metadata is not null && command.Metadata.TryGetValue("Filter", out var stated) && stated is not IFilterExpression { Root: null })
            filters.Add(stated);
        if (command is IFilterableCommand { Filter.Root: not null } filterable)
            filters.Add(filterable.Filter);

        return filters;
    }

    // Whether every filter is one equality on the key, and all of them on the same value. A write reaches one resource by its key, so any
    // other filter would be answered by writing to rows it does not select, or by leaving out rows it does (FDW-10333). The value is
    // null when there is no filter.
    private protected static bool SelectsOneByKey(List<object> filters, string? primaryKey, out object? value)
    {
        value = null;
        foreach (var filter in filters)
        {
            var node = (filter as IFilterExpression)?.Root;
            while (node is FilterGroup { Nodes.Count: 1 } only)
                node = only.Nodes[0];

            if (node is not FilterCondition { Value: { } selected } condition
                || condition.Operator.Id != FilterOperators.ByName("Equal").Id
                || !IsKey(condition.PropertyName, primaryKey)
                || (value is not null && !value.Equals(selected)))
                return false;

            value = selected;
        }

        return true;
    }

    // The key is the container's primary key; a container that declares none is addressed by Id.
    private static bool IsKey(string propertyName, string? primaryKey) =>
        primaryKey is null
            ? string.Equals(propertyName, "Id", StringComparison.OrdinalIgnoreCase)
            : string.Equals(propertyName, primaryKey, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Builds OData $filter query string from hierarchical filter expression.
    /// </summary>
    /// <param name="filter">The filter expression.</param>
    /// <returns>OData filter string (e.g., "(Name eq 'Acme' or Name eq 'Corp') and IsActive eq true").</returns>
    protected static string BuildODataFilter(IFilterExpression filter)
    {
        if (filter?.Root == null)
        {
            return string.Empty;
        }

        return BuildODataNode(filter.Root);
    }

    /// <summary>
    /// Recursively builds OData filter for a filter node (condition or group).
    /// </summary>
    private static string BuildODataNode(IFilterNode node)
    {
        // The node's kind names its handler; a node that is neither a condition nor a group has no kind and is refused.
        var kind = FilterNodeKinds.Of(node);
        var handler = ReferenceEquals(kind, FilterNodeKinds.NotFound)
            ? ODataFilterNodeHandlers.NotFound
            : ODataFilterNodeHandlers.ByName(kind.Name);
        if (ReferenceEquals(handler, ODataFilterNodeHandlers.NotFound))
        {
            ODataCommandTranslatorBaseLog.UnknownFilterNodeType(
                NullLogger<ODataCommandTranslatorBase>.Instance, node.GetType().Name);
            throw new InvalidOperationException($"Unknown filter node type: {node.GetType().Name}");
        }

        return handler.Build(node);
    }

    /// <summary>
    /// Builds OData filter for a single condition.
    /// </summary>
    internal static string BuildODataCondition(FilterCondition condition)
    {
        var odataCondition = $"{condition.PropertyName} {condition.Operator.ODataOperator}";

        if (condition.Operator.RequiresValue)
        {
            var formattedValue = condition.Operator.FormatODataValue(condition.Value);
            odataCondition += $" {formattedValue}";
        }

        return odataCondition;
    }

    /// <summary>
    /// Builds OData filter for a group of conditions with proper parentheses for precedence.
    /// </summary>
    internal static string BuildODataGroup(FilterGroup group)
    {
        var clauses = new List<string>();

        foreach (var childNode in group.Nodes)
        {
            var clause = BuildODataNode(childNode);
            if (!string.IsNullOrEmpty(clause))
            {
                clauses.Add(clause);
            }
        }

        if (clauses.Count == 0)
        {
            return string.Empty;
        }

        if (clauses.Count == 1)
        {
            return clauses[0]; // Single condition doesn't need parentheses
        }

        var logicalOp = group.Operator == LogicalOperator.Or ? " or " : " and ";
        var joined = string.Join(logicalOp, clauses);

        return $"({joined})"; // Always wrap groups in parentheses for precedence
    }

    /// <summary>
    /// Builds an OData $orderby query string from ordering expression.
    /// </summary>
    /// <param name="ordering">The ordering expression.</param>
    /// <returns>The OData $orderby query string (without "$orderby=" prefix).</returns>
    protected static string BuildODataOrderBy(IOrderingExpression ordering)
    {
        var clauses = new List<string>();

        foreach (var field in ordering.OrderedFields)
        {
            var direction = field.Direction.IsAscending ? " asc" : " desc";
            clauses.Add($"{field.PropertyName}{direction}");
        }

        return string.Join(", ", clauses);
    }

    /// <summary>
    /// Builds OData $top and $skip query parameters from paging expression.
    /// </summary>
    /// <param name="paging">The paging expression.</param>
    /// <param name="queryParams">Dictionary to add paging parameters to.</param>
    protected static void AddODataPaging(IPagingExpression paging, IDictionary<string, string> queryParams)
    {
        if (paging.Skip > 0)
        {
            queryParams["$skip"] = paging.Skip.ToString(CultureInfo.InvariantCulture);
        }

        if (paging.Take.HasValue && paging.Take.Value > 0)
        {
            queryParams["$top"] = paging.Take.Value.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Builds an OData $select query string from projection expression.
    /// </summary>
    /// <param name="projection">The projection expression.</param>
    /// <returns>The OData $select query string (without "$select=" prefix).</returns>
    protected static string BuildODataSelect(IProjectionExpression projection)
    {
        return string.Join(",", projection.PropertyNames ?? []);
    }
}
