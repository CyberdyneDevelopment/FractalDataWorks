using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.CommandVerbs;
using Fdw.Services.Connections.Http.Abstractions.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions;

/// <summary>
/// Base class for HTTP protocol types in the TypeOption pattern.
/// </summary>
/// <remarks>
/// <para>
/// This base class provides common HTTP protocol functionality and defines
/// virtual extension points for protocol-specific behavior. Derived classes
/// override the virtual methods to implement protocol-specific logic.
/// </para>
/// <para>
/// Extension points:
/// <list type="bullet">
/// <item><description><see cref="BuildRequestBody"/> - Build the request body content</description></item>
/// <item><description><see cref="GetHttpMethod"/> - Determine the HTTP method to use</description></item>
/// <item><description><see cref="GetRequestPath"/> - Build the request path/URL</description></item>
/// <item><description><see cref="ConfigureRequestHeaders"/> - Add protocol-specific headers</description></item>
/// <item><description><see cref="ExtractResult"/> - Extract the result from response content</description></item>
/// </list>
/// </para>
/// </remarks>
public abstract class HttpProtocolBase : TypeOptionBase<HttpProtocolBase>, IHttpProtocol
{
    /// <summary>Whether this protocol can express a filter in the request it builds.</summary>
    /// <param name="filter">The filter the command carries.</param>
    /// <returns><see langword="true"/> when the request will carry it; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// False by default, which is the safe reading IQueryCapability names: a protocol that has not
    /// said it expresses a filter is assumed not to, because the alternative is believing a filter
    /// reached the server when it did not and returning unfiltered rows as a success.
    ///
    /// Declared per protocol rather than per connection because the answer differs behind one
    /// adapter — OData writes $filter, SOAP has nowhere to put one — and only the protocol knows
    /// the vocabulary of the request it is about to build.
    /// </remarks>
    public virtual bool CanExpressFilter(IFilterExpression filter) => false;

    /// <summary>Whether the request this protocol builds for a delete or an update carries the rows the command is limited to.</summary>
    /// <remarks>
    /// False by default, and every protocol here leaves it so: none of them puts a write's filter or its soft-delete options in its request, so a write that
    /// has either is refused (<see cref="RefuseUnsentWriteRows"/>) and never sent to the whole resource (FDW-10328). A protocol that does put them in,
    /// by building the address of one row or a filter argument, overrides this. <see cref="CanExpressFilter"/> answers for a query only.
    /// </remarks>
    public virtual bool SendsWriteRows => false;

    /// <summary>Whether this protocol can express an ordering in the request it builds.</summary>
    /// <param name="ordering">The ordering the command carries.</param>
    /// <returns><see langword="true"/> when the request will carry it; otherwise <see langword="false"/>.</returns>
    public virtual bool CanExpressOrdering(IOrderingExpression ordering) => false;

    /// <summary>Whether this protocol can express a page in the request it builds.</summary>
    /// <param name="paging">The page the command carries.</param>
    /// <returns><see langword="true"/> when the request will carry it; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Paging is the one that goes wrong most quietly: a protocol that ignores Skip returns the
    /// first page forever, and every page looks like it worked.
    /// </remarks>
    public virtual bool CanExpressPaging(IPagingExpression paging) => false;

    /// <summary>
    /// Default JSON serializer options for protocols that use JSON.
    /// </summary>
    protected static readonly JsonSerializerOptions DefaultJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpProtocolBase"/> class.
    /// </summary>
    /// <param name="name">The name of the HTTP protocol.</param>
    /// <param name="description">The description of the HTTP protocol.</param>
    /// <param name="defaultContentType">The default content type for this protocol.</param>
    protected HttpProtocolBase(string name, string description, string defaultContentType)
        : base(name)
    {
        Description = description;
        DefaultContentType = defaultContentType;
    }

    /// <inheritdoc/>
    public new string Description { get; }

    /// <inheritdoc/>
    public string DefaultContentType { get; }

    /// <inheritdoc/>
    /// <remarks>The base maps the four commands <see cref="GetHttpMethod"/> names: Query, Insert, Update and Delete.</remarks>
    public virtual bool Maps(string commandType) => commandType is "Query" or "Insert" or "Update" or "Delete";

    /// <inheritdoc />
    public virtual int InsertRowsPerRequest => 1;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual async Task<Result<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            if (RefuseUnlistedCommandType(command, context.LoggerFactory.CreateLogger<HttpProtocolBase>()) is { IsSuccess: false } unlisted)
                return unlisted.PassUp<HttpRequestMessage>();

            if (RefuseUnsentWriteRows(command, container, context.LoggerFactory.CreateLogger<HttpProtocolBase>()) is { IsSuccess: false } unsent)
                return unsent.PassUp<HttpRequestMessage>();

            // Get request components via virtual methods
            var method = GetHttpMethod(command, container, context);
            var path = GetRequestPath(command, container, context);
            if (!path.HasSucceeded(out var pathValue))
            {
                return path.PassUp<HttpRequestMessage>();
            }

            var request = new HttpRequestMessage(method, pathValue!);

            // Build body if needed
            var bodyResult = await BuildRequestBody(command, container, context, cancellationToken).ConfigureAwait(false);
            if (!bodyResult.HasSucceeded(out var body))
            {
                return bodyResult.PassUp<HttpRequestMessage>();
            }

            if (body is not null)
            {
                request.Content = body;
            }

            // Configure headers
            ConfigureRequestHeaders(request, command, container, context);

            return Result<HttpRequestMessage>.Succeeded(request);
        }
        catch (Exception ex)
        {
            return Failure.From(HttpResultCodes.ByName("CommandTranslationFailed"), context.LoggerFactory.CreateLogger<HttpProtocolBase>(), ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 119999)]
    [ReturnsResultCodeRange(130000, 159999)]
    public virtual async Task<Result<object?>> ProcessResponse(
        HttpResponseMessage response,
        IStorageContainer container,
        Type resultType,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        // Check for HTTP-level errors first
        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return Failure.From(HttpResultCodes.ByName("HttpErrorResponse"), context.LoggerFactory.CreateLogger<HttpProtocolBase>(), ResultDetails.Create()
                    .With("StatusCode", (int)response.StatusCode)
                    .With("ReasonPhrase", response.ReasonPhrase ?? string.Empty)
                    .With("ErrorContent", errorContent));
        }

        var content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(content))
        {
            return Result<object?>.NoValue();
        }

        if (IsRowCollectionType(resultType) && HasRowReaderForFormat(container))
        {
            return ExtractRowsFromContent(content, container, context.LoggerFactory.CreateLogger<HttpProtocolBase>());
        }

        // Delegate to virtual method for protocol-specific extraction
        return await ExtractResult(content, response, resultType, context, cancellationToken).ConfigureAwait(false);
    }

    #region Virtual Extension Points

    /// <summary>
    /// Gets the HTTP method to use for the request.
    /// </summary>
    /// <param name="command">The data command being translated.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <returns>The HTTP method to use.</returns>
    protected virtual HttpMethod GetHttpMethod(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context)
    {
        // The verb of the command type: GET for a query, PUT for an update, DELETE for a delete, POST for the rest. A command type with no
        // verb was refused by Translate before this is asked (CommandTypeUnsupported); asked directly, it is a defect of the caller.
        var verb = HttpCommandVerbs.ByName(command.CommandType);
        return ReferenceEquals(verb, HttpCommandVerbs.NotFound)
            ? throw new InvalidOperationException($"Protocol '{Name}' has no HTTP verb for the data command type '{command.CommandType}'; Translate refuses it first.")
            : new HttpMethod(verb.HttpMethodName);
    }

    /// <summary>Refuses a data command type that has no entry in <see cref="HttpCommandVerbs"/>, so no HTTP method can be named for it.</summary>
    /// <param name="command">The data command being translated.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The coded failure, or a success when the command type has a verb.</returns>
    [ReturnsResultCodes(64001)]
    protected Result RefuseUnlistedCommandType(IDataCommand command, ILogger logger)
        => ReferenceEquals(HttpCommandVerbs.ByName(command.CommandType), HttpCommandVerbs.NotFound)
            ? Failure.From(HttpResultCodes.ByName("CommandTypeUnsupported"), logger, ResultDetails.Create("Protocol", Name, "CommandType", command.CommandType))
            : Result.Succeeded();

    /// <summary>
    /// Refuses a delete or an update that is limited to some rows when this protocol's request does not carry the limit (<see cref="SendsWriteRows"/>):
    /// sent without it, the request reaches the whole resource (FDW-10328).
    /// </summary>
    /// <param name="command">The data command being translated.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The coded failure, or a success when the command is a query, has no limit, or the protocol sends it.</returns>
    /// <remarks>Every protocol calls it before it builds a request; one that overrides <see cref="Translate"/> calls it there.</remarks>
    [ReturnsResultCodes(21022)]
    protected Result RefuseUnsentWriteRows(IDataCommand command, IStorageContainer container, ILogger logger)
        => !SendsWriteRows && WriteLimit(command) is { } limit
            ? Failure.From(
                HttpResultCodes.ByName("WriteRowsNotSent"), logger,
                ResultDetails.Create("Protocol", Name, "Limit", limit, "CommandType", command.CommandType).With("Container", container.Name))
            : Result.Succeeded();

    // What limits the rows a write reaches: its filter, or the soft-delete options of a delete that flags rows. Null for a query and for a write with neither.
    private static string? WriteLimit(IDataCommand command) =>
        command is IQueryCommand ? null
        : command is IFilterableCommand { Filter.Root: not null } ? "filter"
        : command is IDeleteScopeCommand { FlagsRows: true } ? "soft delete"
        : null;

    /// <summary>
    /// Gets the request path for the HTTP request.
    /// </summary>
    /// <param name="command">The data command being translated.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <returns>The request path (relative or absolute URL), or ContainerPathMissing when the container declares none.</returns>
    /// <remarks>
    /// Why a failure and not the container's name: an Http container is addressed by its path, and a container stored
    /// without one is a configuration defect. Its name is a label, never a resource address (FDW-3580).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result<string> GetRequestPath(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context)
    {
        return container.Path?.PathValue is { Length: > 0 } path
            ? Result<string>.Succeeded(path)
            : Failure.From(HttpResultCodes.ByName("ContainerPathMissing"), context.LoggerFactory.CreateLogger<HttpProtocolBase>(), ResultDetails.Create().With("ContainerName", container.Name));
    }

    /// <summary>
    /// Builds the request body content.
    /// </summary>
    /// <param name="command">The data command being translated.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The HTTP content for the request body, or null for no body.</returns>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Task<Result<HttpContent?>> BuildRequestBody(
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        // Default: no body for GET, JSON body for mutations
        if (string.Equals(command.CommandType, "Query", StringComparison.Ordinal))
        {
            return Task.FromResult(Result<HttpContent?>.NoValue());
        }

        // For commands with input data, serialize to JSON
        if (command is IDataCommandWithInput commandWithInput && commandWithInput.InputData is not null)
        {
            var json = JsonSerializer.Serialize(RequestInput(command, commandWithInput), DefaultJsonOptions);
            var content = new StringContent(json, System.Text.Encoding.UTF8, DefaultContentType);
            return Task.FromResult(Result<HttpContent?>.Succeeded(content));
        }

        return Task.FromResult(Result<HttpContent?>.NoValue());
    }

    /// <summary>
    /// Reads the input one HTTP request carries. An insert holds its rows as a list, and one request writes one row: the
    /// single row is the input, and an insert of any other number of rows is refused (the translation catches the
    /// exception and answers a CommandTranslationFailed failure). Every other command's input is its data as given.
    /// </summary>
    /// <param name="command">The data command being translated.</param>
    /// <param name="input">The same command, as one that carries input.</param>
    /// <returns>The object the request body or variables carry.</returns>
    /// <exception cref="InvalidOperationException">The command is an insert of a number of rows other than one.</exception>
    protected object? RequestInput(IDataCommand command, IDataCommandWithInput input)
    {
        if (!string.Equals(command.CommandType, "Insert", StringComparison.Ordinal) || input.InputData is not System.Collections.IEnumerable rows)
        {
            return input.InputData;
        }

        var held = rows.Cast<object?>().ToList();
        if (held.Count > InsertRowsPerRequest)
        {
            throw new InvalidOperationException($"An HTTP request writes up to {InsertRowsPerRequest} insert rows; the command carries {held.Count}.");
        }

        // A protocol that sends a list sends one for every request, so a last batch of one row is still a list.
        return InsertRowsPerRequest == 1 ? held[0] : held;
    }

    /// <summary>
    /// Configures request headers for the HTTP request.
    /// </summary>
    /// <param name="request">The HTTP request message.</param>
    /// <param name="command">The data command being translated.</param>
    /// <param name="container">The storage container.</param>
    /// <param name="context">The protocol context.</param>
    protected virtual void ConfigureRequestHeaders(
        HttpRequestMessage request,
        IDataCommand command,
        IStorageContainer container,
        HttpProtocolContext context)
    {
        // Default: set Accept header
        request.Headers.Accept.ParseAdd(DefaultContentType);
    }

    /// <summary>
    /// Extracts the result from the response content.
    /// </summary>
    /// <remarks>
    /// Row-collection result types are handled by <see cref="ProcessResponse"/> before this
    /// method is called; this method handles all other types via JSON deserialization.
    /// </remarks>
    /// <param name="content">The response content as a string.</param>
    /// <param name="response">The full HTTP response.</param>
    /// <param name="resultType">The expected result type.</param>
    /// <param name="context">The protocol context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The extracted result.</returns>
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    [ReturnsResultCodeRange(130000, 159999)]
    protected virtual Task<Result<object?>> ExtractResult(
        string content,
        HttpResponseMessage response,
        Type resultType,
        HttpProtocolContext context,
        CancellationToken cancellationToken)
    {
        // Default: JSON deserialization
        try
        {
            var result = JsonSerializer.Deserialize(content, resultType, DefaultJsonOptions);
            return Task.FromResult(result is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(result));
        }
        catch (JsonException ex)
        {
            return Task.FromResult<Result<object?>>(Failure.From(HttpResultCodes.ByName("ResponseDeserializationFailed"), context.LoggerFactory.CreateLogger<HttpProtocolBase>(), ResultDetails.Create().With("ErrorMessage", ex.Message)));
        }
    }

    #endregion

    #region Row Extraction Helpers

    /// <summary>
    /// Returns true when a row source reader is available for the container's format. This base lives in a netstandard2.0
    /// assembly that cannot reach the net11 <c>RecordSourceTypes</c> collection, so it knows no format; the net11 protocol
    /// bases (REST, GraphQL, SOAP) answer through <c>FormatRowReaders</c> for every registered format.
    /// </summary>
    /// <param name="container">The container whose <see cref="IStorageContainer.Format"/> is checked.</param>
    /// <returns>True when <see cref="TryCreateRowReader"/> can produce a reader for this format.</returns>
    protected virtual bool HasRowReaderForFormat(IStorageContainer container) => false;

    /// <summary>
    /// Creates a row source reader for the container's format over the supplied content stream.
    /// </summary>
    /// <param name="container">The container carrying the format and the format's choices in its metadata.</param>
    /// <param name="content">The response content stream.</param>
    /// <returns>
    /// A reader positioned before the first row; null when this protocol has no reader for the format; or the failure naming a
    /// format choice the container leaves out (FDW-3823: no choice is defaulted).
    /// </returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result<IRowSourceReader?> TryCreateRowReader(IStorageContainer container, Stream content)
        => Result<IRowSourceReader?>.NoValue();

    /// <summary>
    /// Opens a streaming record source over response content, using the same format resolution and
    /// row-extraction metadata as <see cref="TryCreateRowReader"/>.
    /// </summary>
    /// <param name="container">The container carrying the format and the format's choices.</param>
    /// <param name="content">The response content stream. The returned source reads from it lazily.</param>
    /// <param name="fields">The container's fields, used to build the record schema once.</param>
    /// <param name="logger">Optional logger threaded to the created source.</param>
    /// <returns>A record source over the content; null when no reader exists for the format; or the failure naming a choice the
    /// container leaves out.</returns>
    /// <remarks>
    /// The caller owns the returned source AND the stream it reads from: the read is lazy, so neither
    /// can be disposed when this method returns. Format dispatch is deliberately shared with the
    /// materializing path rather than duplicated -- a streaming read and a buffered read of the same
    /// container must not be able to disagree about what the rows are.
    /// </remarks>
    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IRecordSource<DataRecord>?> TryOpenRecordSource(
        IStorageContainer container,
        Stream content,
        IReadOnlyList<IDataField> fields,
        ILogger? logger = null)
    {
        var reader = TryCreateRowReader(container, content);
        if (!reader.HasSucceeded(out var readerValue))
        {
            return reader.PassUp<IRecordSource<DataRecord>?>();
        }

        return readerValue is null ? Result<IRecordSource<DataRecord>?>.NoValue() : Result<IRecordSource<DataRecord>?>.Succeeded(new CursorRecordSource(readerValue, fields, logger?.ForOwner<RecordSourceTypeBase>()));
    }

    /// <summary>
    /// Extracts rows as <see cref="List{T}"/> of <c>Dictionary&lt;string, object?&gt;</c>
    /// from response content using the row reader resolved for the container's format via
    /// <see cref="TryCreateRowReader"/>.
    /// </summary>
    /// <param name="content">Raw response body.</param>
    /// <param name="container">The storage container whose format and metadata drive the reader.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <returns>
    /// A success result containing the extracted rows, or a failure with
    /// <c>ResponseRowExtractionFailed</c> if parsing fails or no reader is available for the format, or the
    /// failure naming a format choice the container leaves out.
    /// </returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected Result<object?> ExtractRowsFromContent(
        string content,
        IStorageContainer container,
        ILogger logger)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(content);
            using var stream = new MemoryStream(bytes);

            var created = TryCreateRowReader(container, stream);
            if (!created.HasSucceeded(out var createdValue))
            {
                return created.PassUp<object?>();
            }

            using var src = createdValue;
            if (src is null)
            {
                return Failure.From(HttpResultCodes.ByName("ResponseRowExtractionFailed"), logger, ResultDetails.Create().With("ErrorMessage",
                        $"No row source reader available for format '{container.Format?.Name}'."));
            }

            var rows = new List<Dictionary<string, object?>>();
            while (src.Read())
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < src.FieldCount; i++)
                    row[src.GetFieldName(i)] = src.GetValue(i);
                rows.Add(row);
            }

            // Why the reader is asked: a reader that ends on malformed content says so rather than throwing (FDW-4971); the rows read
            // before it are not an answer.
            if (src is IReportsReadFailure { ReadFailure: { } failure })
            {
                return Failure.From(HttpResultCodes.ByName("ResponseRowExtractionFailed"), logger, ResultDetails.Create().With("ErrorMessage", failure.Message));
            }

            return Result<object?>.Succeeded(rows);
        }
        catch (Exception ex)
        {
            return Failure.From(HttpResultCodes.ByName("ResponseRowExtractionFailed"), logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    /// <summary>
    /// Returns true when <paramref name="resultType"/> is a collection of string-keyed dictionaries
    /// (IEnumerable&lt;Dictionary&lt;string,object?&gt;&gt; or compatible).
    /// </summary>
    /// <remarks>
    /// Recognised generic definitions: IEnumerable&lt;T&gt;, List&lt;T&gt;, ICollection&lt;T&gt;,
    /// IList&lt;T&gt;, IReadOnlyList&lt;T&gt;. Element T must be Dictionary&lt;string,?&gt; or
    /// IDictionary&lt;string,?&gt;.
    /// </remarks>
    protected static bool IsRowCollectionType(Type resultType)
    {
        if (!resultType.IsGenericType)
            return false;

        var genericDef = resultType.GetGenericTypeDefinition();
        var isEnumerableVariant =
            genericDef == typeof(IEnumerable<>) ||
            genericDef == typeof(List<>) ||
            genericDef == typeof(ICollection<>) ||
            genericDef == typeof(IReadOnlyList<>) ||
            genericDef == typeof(IList<>);

        if (!isEnumerableVariant)
            return false;

        var elementType = resultType.GetGenericArguments()[0];
        return IsDictionaryRowType(elementType) || IsDynamicRowType(elementType);
    }

    private static bool IsDictionaryRowType(Type t)
    {
        if (!t.IsGenericType)
            return false;

        var def = t.GetGenericTypeDefinition();
        if (def != typeof(Dictionary<,>) && def != typeof(IDictionary<,>))
            return false;

        return t.GetGenericArguments()[0] == typeof(string);
    }

    private static bool IsDynamicRowType(Type t)
        => t.Equals(typeof(object))
        || t.Equals(typeof(global::Fdw.Data.DataContainers.Abstractions.IDataRow))
        || t.Equals(typeof(global::Fdw.Data.DataContainers.Abstractions.DataRow));

    #endregion
}
