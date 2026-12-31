using Fdw.Data.RowSources.Abstractions;
using System.IO;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Connections.Http.Abstractions;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.CommandVerbs;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions;
using Fdw.Services.Connections.Http.Abstractions.Results;
using Fdw.Services.Connections.Http.Protocols.GraphQLOperators;
using Fdw.Services.Connections.Http.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Http.Protocols;

/// <summary>
/// Base class for GraphQL protocol implementations.
/// </summary>
/// <remarks>
/// <para>
/// This base class handles common GraphQL concerns:
/// <list type="bullet">
/// <item><description>Query/mutation building from data commands</description></item>
/// <item><description>Variables serialization</description></item>
/// <item><description>Response parsing (data + errors)</description></item>
/// <item><description>Error handling and extraction</description></item>
/// </list>
/// </para>
/// <para>
/// Derived classes override virtual methods to customize:
/// <list type="bullet">
/// <item><description><see cref="BuildGraphQLQuery"/> - Build query string from command</description></item>
/// <item><description><see cref="BuildVariables"/> - Build variables object from command</description></item>
/// <item><description><see cref="GetOperationName"/> - Determine operation name</description></item>
/// <item><description><see cref="ExtractDataFromResponse"/> - Extract typed data from response</description></item>
/// </list>
/// </para>
/// <para>
/// GraphQL request format:
/// <code>
/// {
///   "query": "query GetUsers($filter: UserFilter) { users(filter: $filter) { id name } }",
///   "operationName": "GetUsers",
///   "variables": { "filter": { "active": true } }
/// }
/// </code>
/// </para>
/// </remarks>
public abstract class GraphQLProtocolBase : HttpProtocolBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GraphQLProtocolBase"/> class.
    /// </summary>
    /// <param name="name">The name of the protocol.</param>
    /// <param name="description">The description of the protocol.</param>
    protected GraphQLProtocolBase(string name, string description)
        : base(name, description, "application/json")
    {
    }

    /// <inheritdoc/>
    [ExcludeFromCodeCoverage(Justification = "Orchestrating method - tested via integration tests")]
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override async Task<Result<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            if (Refused(command, container, context.LoggerFactory.CreateLogger<GraphQLProtocolBase>()) is { IsSuccess: false } refused)
                return refused.PassUp<HttpRequestMessage>();

            if (command is IQueryCommand queryCommand
                && queryCommand.Filter?.Root is { } filterRoot
                && FirstUnsupportedNode(filterRoot) is { } unsupported)
            {
                return Failure.From(HttpResultCodes.ByName("UnsupportedFilterOperator"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), unsupported is IFilterCondition unsupportedCondition
                        ? ResultDetails.Create(
                            "Protocol", Name,
                            "Operator", unsupportedCondition.Operator.Name,
                            "Field", unsupportedCondition.PropertyName)
                        : ResultDetails.Create(
                            "Protocol", Name,
                            "Operator", unsupported.GetType().Name,
                            "Field", "(unrecognized filter node)"));
            }

            // GraphQL always uses POST
            var endpoint = GetRequestPath(command, container, context);
            if (!endpoint.HasSucceeded(out var endpointValue))
            {
                return endpoint.PassUp<HttpRequestMessage>();
            }

            var request = new HttpRequestMessage(HttpMethod.Post, endpointValue!);

            // Build GraphQL request body
            var bodyResult = await BuildGraphQLRequestBody(command, container, context, cancellationToken).ConfigureAwait(false);
            if (!bodyResult.HasSucceeded(out var body))
            {
                return bodyResult.PassUp<HttpRequestMessage>();
            }

            request.Content = new StringContent(body!, Encoding.UTF8, DefaultContentType);

            // Configure headers
            ConfigureRequestHeaders(request, command, container, context);
            ConfigureGraphQLHeaders(request, context);

            return Result<HttpRequestMessage>.Succeeded(request);
        }
        catch (Exception ex)
        {
            return Failure.From(HttpResultCodes.ByName("GraphQLRequestBuildFailed"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    // The refusal of a command no GraphQL request here can carry, before one is built; a success when it can be sent.
    [ReturnsResultCodes(21014, 21022)]
    private Result Refused(IDataCommand command, IStorageContainer container, ILogger logger)
    {
        // A request reads one resource: a gathered join would be sent as though it were not stated (FDW-8143).
        if (command is IQueryCommand read && OtherContainerReads.First(read.Filter, read.Joins) is { } other)
        {
            return Failure.From(HttpResultCodes.ByName("UnsupportedRelatedRead"), logger, ResultDetails.Create("Protocol", Name, "Container", other));
        }

        // The variables hold a query's filter and never a mutation's, so a mutation that has one would reach every row (FDW-10328).
        return RefuseUnsentWriteRows(command, container, logger);
    }

    /// <inheritdoc/>
    [ExcludeFromCodeCoverage(Justification = "Orchestrating method - tested via integration tests")]
    [ReturnsResultCodeRange(20000, 119999)]
    [ReturnsResultCodeRange(130000, 159999)]
    public override async Task<Result<object?>> ProcessResponse(
        HttpResponseMessage response,
        IStorageContainer container,
        Type resultType,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        // GraphQL may return 200 even with errors
        if (string.IsNullOrWhiteSpace(content))
        {
            if (!response.IsSuccessStatusCode)
            {
                return Failure.From(HttpResultCodes.ByName("GraphQLHttpError"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), ResultDetails.Create()
                        .With("StatusCode", (int)response.StatusCode)
                        .With("ReasonPhrase", response.ReasonPhrase ?? HttpPlaceholders.NoReasonPhrase));
            }
            return Result<object?>.NoValue();
        }

        GraphQLResponse? graphqlResponse;
        try
        {
            graphqlResponse = JsonSerializer.Deserialize<GraphQLResponse>(content, DefaultJsonOptions);
        }
        catch (Exception ex)
        {
            return Failure.From(HttpResultCodes.ByName("GraphQLResponseParseFailed"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), ResultDetails.Create().With("ErrorMessage", ex.Message));
        }

        if (graphqlResponse is null)
        {
            return Failure.From(HttpResultCodes.ByName("GraphQLEmptyResponse"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>());
        }

        // Check for GraphQL errors
        if (graphqlResponse.Errors is not null && graphqlResponse.Errors.Count > 0)
        {
            var errorMessages = new List<string>();
            foreach (var error in graphqlResponse.Errors)
            {
                var message = FormatGraphQLError(error);
                errorMessages.Add(message);
            }
            return Failure.From(HttpResultCodes.ByName("GraphQLError"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), ResultDetails.Create().With("ErrorMessage", string.Join("; ", errorMessages)));
        }

        // HTTP error without GraphQL errors
        if (!response.IsSuccessStatusCode)
        {
            return Failure.From(HttpResultCodes.ByName("GraphQLHttpError"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), ResultDetails.Create()
                    .With("StatusCode", (int)response.StatusCode)
                    .With("ReasonPhrase", response.ReasonPhrase ?? HttpPlaceholders.NoReasonPhrase));
        }

        // Extract data
        return await ExtractDataFromResponse(graphqlResponse, resultType, context, cancellationToken).ConfigureAwait(false);
    }

    #region Virtual Extension Points

    /// <summary>
    /// Builds the complete GraphQL request body.
    /// </summary>
    /// <param name="command">The data command.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The JSON request body.</returns>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual async Task<Result<string>> BuildGraphQLRequestBody(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        var queryResult = await BuildGraphQLQuery(command, container, context, cancellationToken).ConfigureAwait(false);
        if (!queryResult.HasSucceeded(out var query))
        {
            return queryResult.PassUp<string>();
        }

        var variables = await BuildVariables(command, container, context, cancellationToken).ConfigureAwait(false);
        var operationName = GetOperationName(command, container, context);

        var requestBody = new GraphQLRequest
        {
            Query = query!,
            OperationName = operationName,
            Variables = variables
        };

        var json = JsonSerializer.Serialize(requestBody, DefaultJsonOptions);
        return Result<string>.Succeeded(json);
    }

    /// <summary>
    /// Builds the GraphQL query or mutation string from the data command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Override this method to customize query generation. By default, uses the command's
    /// Metadata["GraphQLQuery"] if available, otherwise builds a simple query from the command.
    /// </para>
    /// <para>
    /// For complex scenarios, you might generate queries from:
    /// <list type="bullet">
    /// <item><description>Pre-defined query templates</description></item>
    /// <item><description>Introspection-based query building</description></item>
    /// <item><description>Command metadata containing full queries</description></item>
    /// </list>
    /// </para>
    /// </remarks>
    /// <param name="command">The data command.</param>
    /// <param name="container">The storage container with schema info.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The GraphQL query string.</returns>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Task<Result<string>> BuildGraphQLQuery(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        // Check for explicit query in metadata
        if (command.Metadata.TryGetValue("GraphQLQuery", out var queryObj) && queryObj is string explicitQuery)
        {
            return Task.FromResult(Result<string>.Succeeded(explicitQuery));
        }

        // Build query from command type: the verb states the mutation it is sent as, or none for a query
        var verb = HttpCommandVerbs.ByName(command.CommandType);
        if (ReferenceEquals(verb, HttpCommandVerbs.NotFound))
        {
            return Task.FromResult<Result<string>>(Failure.From(HttpResultCodes.ByName("CommandTypeUnsupported"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), ResultDetails.Create("Protocol", Name, "CommandType", command.CommandType)));
        }

        var query = verb.GraphQLMutationAction is { } action
            ? BuildMutationOperation(command, container, action)
            : BuildQueryOperation(command, container);

        return Task.FromResult(Result<string>.Succeeded(query));
    }

    /// <summary>
    /// Builds a query operation from the command.
    /// </summary>
    protected virtual string BuildQueryOperation(IDataCommand command, IStorageContainer container)
    {
        var typeName = GetGraphQLTypeName(container.Name);
        var fieldList = BuildFieldSelection(container);

        // Build filter arguments if present
        var args = BuildQueryArguments(command);

        return $"query {{ {typeName}{args} {{ {fieldList} }} }}";
    }

    /// <summary>
    /// Builds a mutation operation from the command.
    /// </summary>
    protected virtual string BuildMutationOperation(IDataCommand command, IStorageContainer container, string action)
    {
        var typeName = GetGraphQLTypeName(container.Name);
        var mutationName = $"{action}{typeName}";
        var fieldList = BuildFieldSelection(container);

        return $"mutation {{ {mutationName}(input: $input) {{ {fieldList} }} }}";
    }

    /// <summary>
    /// Gets the GraphQL type name from the container name.
    /// </summary>
    protected virtual string GetGraphQLTypeName(string containerName)
    {
        // Convert to camelCase for GraphQL convention
        if (string.IsNullOrEmpty(containerName))
        {
            return "data";
        }

        return char.ToLowerInvariant(containerName[0]) + containerName.Substring(1);
    }

    /// <summary>
    /// Builds the field selection for the query.
    /// </summary>
    protected virtual string BuildFieldSelection(IStorageContainer container)
    {
        // Use container schema if available
        if (container?.Schema?.Fields is not null && container.Schema.Fields.Count > 0)
        {
            var fieldNames = new List<string>();
            foreach (var field in container.Schema.Fields)
            {
                fieldNames.Add(field.Name);
            }
            return string.Join(" ", fieldNames);
        }

        // Default: request id and common fields
        return "id";
    }

    /// <summary>
    /// Builds query arguments from the command (filters, pagination, etc.).
    /// </summary>
    protected virtual string BuildQueryArguments(IDataCommand command)
    {
        var args = new List<string>();

        if (command is IQueryCommand queryCommand)
        {
            // Add pagination
            if (queryCommand.Paging is not null)
            {
                if (queryCommand.Paging.Skip > 0)
                {
                    args.Add($"skip: {queryCommand.Paging.Skip}");
                }
                if (queryCommand.Paging.Take > 0)
                {
                    args.Add($"take: {queryCommand.Paging.Take}");
                }
            }

            // Add filter reference (actual filter goes in variables)
            if (queryCommand.Filter is not null)
            {
                args.Add("filter: $filter");
            }

            // Add ordering
            if (queryCommand.Ordering?.OrderedFields?.Count > 0)
            {
                args.Add("orderBy: $orderBy");
            }
        }

        return args.Count > 0 ? $"({string.Join(", ", args)})" : string.Empty;
    }

    /// <summary>
    /// Builds the variables object for the GraphQL request.
    /// </summary>
    /// <param name="command">The data command.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The variables dictionary, or null if no variables.</returns>
    protected virtual Task<IDictionary<string, object?>?> BuildVariables(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        var variables = new Dictionary<string, object?>(StringComparer.Ordinal);

        // Add input data for mutations
        if (command is IDataCommandWithInput commandWithInput && commandWithInput.InputData is not null)
        {
            variables["input"] = RequestInput(command, commandWithInput);
        }

        // Add filter variables
        if (command is IQueryCommand queryCommand && queryCommand.Filter is not null)
        {
            variables["filter"] = BuildFilterVariable(queryCommand.Filter);
        }

        // Add ordering variables
        if (command is IQueryCommand qc && qc.Ordering?.OrderedFields?.Count > 0)
        {
            var orderBy = new List<IDictionary<string, string>>();
            foreach (var field in qc.Ordering.OrderedFields)
            {
                orderBy.Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["field"] = field.PropertyName,
                    ["direction"] = field.Direction.Name.ToUpperInvariant()
                });
            }
            variables["orderBy"] = orderBy;
        }

        return Task.FromResult<IDictionary<string, object?>?>(variables.Count > 0 ? variables : null);
    }

    /// <summary>
    /// Builds the filter variable from a filter expression.
    /// </summary>
    protected virtual object? BuildFilterVariable(IFilterExpression filter)
    {
        if (filter.Root is null)
        {
            return null;
        }

        return BuildFilterObjectFromExpression(filter.Root);
    }

    /// <summary>
    /// Converts a filter node to a GraphQL filter object.
    /// </summary>
    protected virtual object? BuildFilterObjectFromExpression(IFilterNode node)
    {
        if (node is IFilterCondition condition)
        {
            // IsNull/IsNotNull's Value is null by convention, not by anything the type system
            // enforces -- RequiresValue is the actual contract (ODataProtocol checks the same thing
            // for the identical reason). A condition built with a non-null Value against one of these
            // would otherwise silently filter on that value instead of the null check it names.
            var value = condition.Operator.RequiresValue ? condition.Value : null;
            var filterObj = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [condition.PropertyName] = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [MapOperatorToGraphQL(condition.Operator.Name)] = value
                }
            };
            return filterObj;
        }

        if (node is FilterGroup group)
        {
            var conditions = new List<object?>();
            foreach (var child in group.Nodes)
            {
                var childFilter = BuildFilterObjectFromExpression(child);
                if (childFilter is not null)
                {
                    conditions.Add(childFilter);
                }
            }

            var logicalOp = group.Operator.Name;
            return new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [logicalOp.ToUpperInvariant()] = conditions
            };
        }

        return null;
    }

    /// <summary>
    /// Whether <see cref="MapOperatorToGraphQL"/> can correctly represent the given operator.
    /// </summary>
    /// <remarks>
    /// Every operator <see cref="MapOperatorToGraphQL"/> names explicitly. An operator missing from
    /// that switch used to fall through to "eq" silently -- IsNotNull, before this changed, was one
    /// such operator: it rendered identically to IsNull ({{field: {eq: null}}} for both), wrong for
    /// IsNotNull. Both are now named explicitly (IsNull as "eq", IsNotNull as "ne", the same
    /// equal/not-equal vocabulary this class already uses for null comparisons) rather than refused --
    /// refusing a case the mechanism can actually express correctly would just trade a wrong answer
    /// for a needless one. <see cref="Translate"/> refuses only what genuinely has no mapping.
    /// </remarks>
    /// <param name="operatorName">The filter operator's <c>IFilterOperator.Name</c>.</param>
    protected virtual bool SupportsOperator(string operatorName) =>
        !ReferenceEquals(GraphQLOperatorWords.ByName(operatorName), GraphQLOperatorWords.NotFound);

    /// <summary>
    /// Walks a filter tree depth-first and returns the first node -- a condition whose operator
    /// <see cref="SupportsOperator"/> declines, or any node that is neither a condition nor a group --
    /// this protocol cannot express, or <see langword="null"/> when the whole tree is supported.
    /// </summary>
    /// <remarks>
    /// An unrecognized <see cref="IFilterNode"/> implementation is treated as unsupported rather than
    /// silently skipped: <see cref="IFilterNode"/> is a public marker interface, and the safe reading
    /// for anything this protocol doesn't know how to render is "not expressed," never "fine, proceed"
    /// (the same principle <see cref="IQueryCapability"/> documents for a translator generally).
    /// </remarks>
    private IFilterNode? FirstUnsupportedNode(IFilterNode node)
    {
        if (node is IFilterCondition condition)
            return SupportsOperator(condition.Operator.Name) ? null : node;

        if (node is FilterGroup group)
        {
            foreach (var child in group.Nodes)
            {
                var found = FirstUnsupportedNode(child);
                if (found is not null)
                    return found;
            }

            return null;
        }

        return node;
    }

    /// <summary>
    /// Maps a filter operator to GraphQL convention.
    /// </summary>
    protected virtual string MapOperatorToGraphQL(string operatorName)
    {
        // The operator's word; an operator with none is unreachable from Translate, since SupportsOperator gates it before
        // BuildFilterObjectFromExpression (and so this method) is ever reached. Kept as a thrown failure rather than a silent default so
        // a direct call (e.g. a future override forgetting to also override SupportsOperator) fails loud instead of mis-mapping -- see
        // RecordRowMatcher.Matches for the same "should have been rejected first" idiom elsewhere in this codebase.
        var word = GraphQLOperatorWords.ByName(operatorName);
        return ReferenceEquals(word, GraphQLOperatorWords.NotFound)
            ? throw new InvalidOperationException($"Filter operator '{operatorName}' has no GraphQL mapping.")
            : word.Word;
    }

    /// <summary>
    /// Gets the operation name for the GraphQL request.
    /// </summary>
    /// <param name="command">The data command.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <returns>The operation name, or null for anonymous operations.</returns>
    protected virtual string? GetOperationName(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context)
    {
        // Check for explicit operation name in metadata
        if (command.Metadata.TryGetValue("GraphQLOperationName", out var nameObj) && nameObj is string name)
        {
            return name;
        }

        // The verb names the operation, or none; BuildGraphQLQuery refused a command type with no verb before this is asked.
        var verb = HttpCommandVerbs.ByName(command.CommandType);
        return ReferenceEquals(verb, HttpCommandVerbs.NotFound)
            ? throw new InvalidOperationException($"Protocol '{Name}' has no HTTP verb for the data command type '{command.CommandType}'.")
            : verb.OperationPrefix is { } prefix ? $"{prefix}{container.Name}" : null;
    }

    /// <summary>
    /// Configures GraphQL-specific headers.
    /// </summary>
    /// <param name="request">The HTTP request.</param>
    /// <param name="context">The protocol context.</param>
    protected virtual void ConfigureGraphQLHeaders(HttpRequestMessage request, HttpProtocolContext context)
    {
        // Add Accept header for GraphQL
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        // Add API key if configured
        if (!string.IsNullOrEmpty(context.ResolvedApiKey))
        {
            var headerName = HttpAuthenticationTypes.ApiKeyHeaderName;
            if (context.Configuration is HttpConnectionConfigurationBase httpConfig
                && string.Equals(httpConfig.AuthenticationType, "ApiKey", StringComparison.OrdinalIgnoreCase)
                && httpConfig.AdditionalProperties is { Count: > 0 } securityValues
                && securityValues.TryGetValue("ApiKeyHeaderName", out var configuredHeaderName)
                && !string.IsNullOrEmpty(configuredHeaderName))
            {
                headerName = configuredHeaderName;
            }

            request.Headers.TryAddWithoutValidation(headerName, context.ResolvedApiKey);
        }
    }

    /// <summary>
    /// Extracts the typed data from the GraphQL response.
    /// </summary>
    /// <param name="response">The parsed GraphQL response.</param>
    /// <param name="resultType">The expected result type.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The extracted result.</returns>
    [ExcludeFromCodeCoverage(Justification = "Exception path requires type mismatch during deserialization")]
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    [ReturnsResultCodeRange(130000, 159999)]
    protected virtual Task<Result<object?>> ExtractDataFromResponse(
        GraphQLResponse response,
        Type resultType,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        if (response.Data is null)
        {
            return Task.FromResult(Result<object?>.NoValue());
        }

        try
        {
            // GraphQL data is a JsonElement, need to deserialize to target type
            var dataJson = response.Data.Value.GetRawText();

            // Handle string result type
            if (resultType == typeof(string))
            {
                return Task.FromResult(Result<object?>.Succeeded(dataJson));
            }

            // The data is typically { "fieldName": actualData }
            // Try to extract the first property value
            if (response.Data.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in response.Data.Value.EnumerateObject())
                {
                    var propertyJson = property.Value.GetRawText();
                    var result = JsonSerializer.Deserialize(propertyJson, resultType, DefaultJsonOptions);
                    return Task.FromResult(result is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(result));
                }
            }

            // Deserialize directly
            var directResult = JsonSerializer.Deserialize(dataJson, resultType, DefaultJsonOptions);
            return Task.FromResult(directResult is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(directResult));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object?>>(Failure.From(HttpResultCodes.ByName("GraphQLDeserializationFailed"), context.LoggerFactory.CreateLogger<GraphQLProtocolBase>(), ResultDetails.Create().With("ErrorMessage", ex.Message)));
        }
    }

    /// <summary>
    /// Formats a GraphQL error for display.
    /// </summary>
    /// <param name="error">The GraphQL error.</param>
    /// <returns>A formatted error message.</returns>
    protected virtual string FormatGraphQLError(GraphQLError error)
    {
        var message = error.Message ?? string.Empty;

        if (error.Locations is not null && error.Locations.Count > 0)
        {
            var loc = error.Locations[0];
            message += $" at line {loc.Line}, column {loc.Column}";
        }

        if (error.Path is not null && error.Path.Count > 0)
        {
            message += $" (path: {string.Join(".", error.Path)})";
        }

        return message;
    }

    #endregion

    /// <inheritdoc />
    /// <remarks>
    /// Honest per <see cref="SupportsOperator"/> rather than a blanket <see langword="true"/> -- see
    /// <see cref="Translate"/>, which refuses a filter carrying an operator this declines instead of
    /// mapping it to the wrong one.
    /// </remarks>
    public override bool CanExpressFilter(IFilterExpression filter)
        => filter.Root is null || FirstUnsupportedNode(filter.Root) is null;

    /// <inheritdoc />
    public override bool CanExpressOrdering(IOrderingExpression ordering) => true;

    /// <inheritdoc />
    public override bool CanExpressPaging(IPagingExpression paging) => true;

    // Why (FDW-3823): the protocol base knows no format; every protocol that reads a response as rows reads through the format types.
    /// <inheritdoc />
    protected override bool HasRowReaderForFormat(IStorageContainer container)
        => FormatRowReaders.Has(container);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result<IRowSourceReader?> TryCreateRowReader(IStorageContainer container, Stream content)
        => FormatRowReaders.Create(container, content);
}
