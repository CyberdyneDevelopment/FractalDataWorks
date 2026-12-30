namespace Fdw.Web.Clients.Abstractions;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Web.Clients.Abstractions.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>
/// Base class for API clients providing standard HTTP operations with
/// integrated structured logging and Result error handling.
/// </summary>
public abstract class ApiClientBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApiClientBase"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    protected ApiClientBase(HttpClient httpClient, ILogger<ApiClientBase>? logger = null)
    {
        HttpClient = httpClient;
        Logger = logger ?? NullLogger<ApiClientBase>.Instance;
    }

    /// <summary>
    /// Gets the HTTP client.
    /// </summary>
    protected HttpClient HttpClient { get; }

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger<ApiClientBase> Logger { get; }

    /// <summary>
    /// Resolves the absolute request URI for a relative path.
    /// </summary>
    /// <param name="path">The relative request path.</param>
    /// <returns>The absolute URI when a base address is configured; otherwise the path as-is.</returns>
    /// <remarks>
    /// Why: every ClientLog message reports the ABSOLUTE target — a relative path alone hides which
    /// host/port the client actually hit, which is exactly the detail needed when a misconfigured
    /// BaseAddress is the fault. No base address configured is itself diagnostic, so the bare path
    /// (not an invented host) is reported in that case.
    /// </remarks>
    protected string RequestUri(string path)
        => HttpClient.BaseAddress is null ? path : new Uri(HttpClient.BaseAddress, path).ToString();

    /// <summary>
    /// Adds a query parameter that is repeated once for each value to a path (<c>path?name=a&amp;name=b</c>).
    /// </summary>
    /// <param name="path">The relative request path, with no query of its own.</param>
    /// <param name="name">The query parameter's name.</param>
    /// <param name="values">The values, each sent as given and escaped; none leaves the path as it is.</param>
    /// <returns>The path with the parameter.</returns>
    protected static string WithRepeatedQuery(string path, string name, IReadOnlyList<string> values)
        => values.Count == 0
            ? path
            : $"{path}?{string.Join('&', values.Select(value => $"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(value)}"))}";

    /// <summary>
    /// Performs a GET request and deserializes the response.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<T>> Get<T>(string path, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "GET", RequestUri(path));
        try
        {
            var result = await HttpClient.GetFromJsonAsync<T>(path, SharedJsonOptions, ct).ConfigureAwait(false);
            if (result is null)
            {
                return Failure.From(ClientLog<ApiClientBase>.NullResponseBody(Logger, "GET", RequestUri(path)));
            }

            ClientLog<ApiClientBase>.RequestCompleted(Logger, "GET", RequestUri(path));
            return Result<T>.Succeeded(result);
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "GET", path).PassUp<T>();

            // Why branch on StatusCode: GetFromJsonAsync throws on any non-success response, with
            // .NET populating StatusCode from that response since .NET 5 -- a null StatusCode is
            // the transport-level failure (no response at all), which carries no status to map.
            if (ex.StatusCode.HasValue)
            {
                var code = ClientResultCodes.ByName(StatusCode(ex.StatusCode.Value));
                var details = ResultDetails.Create()
                    .With("method", "GET").With("uri", RequestUri(path))
                    .With("statusCode", (int)ex.StatusCode.Value).With("detail", ex.Message);
                return Failure.From(code, Logger, details);
            }

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "GET", RequestUri(path), ex.Message));
        }
        catch (JsonException ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.DeserializationFailed(Logger, ex, "GET", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "GET", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "GET", RequestUri(path), ex.Message));
        }
    }

    /// <summary>
    /// Performs GET requests for a list endpoint that pages, one after another, until the answer says <c>hasMore</c> is false, and answers every item (FDW-8961).
    /// Handles both the paginated envelope (<c>{"items":[...]}</c>) and the flat array (<c>[...]</c>), which is one request. A success carries a
    /// <see cref="LeftOutListMemberMessage"/> for each member the answers' <c>leftOut</c> members state (FDW-8360).
    /// </summary>
    /// <remarks>
    /// Each request after the first adds <c>skip</c>, the number of items read so far; no page size is sent, so the host's paging settings give it. A page that fails ends the
    /// read with its own failure, and the items of the pages before it are not answered, since a shorter list would hide what the later pages hold. A page that says
    /// <c>hasMore</c> and holds no item cannot advance the read and fails it, with <see cref="ClientLog{T}.PageDidNotAdvance"/>; a page that states a <c>skip</c> other than
    /// the one asked (a host that ignores it) fails it too, with <see cref="ClientLog{T}.PageNotFromTheSkipAsked"/>, so the read never goes round the same page. A call that states a page of its own, with a
    /// <c>skip</c> or <c>take</c> in its path, reads that page with <see cref="GetPage{T}"/> and says so by that name.
    /// </remarks>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="path">The relative request path, with its own query or none, and no <c>skip</c> of its own.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Every item of every page, or the failure of the page that failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<IReadOnlyList<T>>> GetList<T>(string path, CancellationToken ct = default)
    {
        var items = new List<T>();
        var leftOut = new List<IGenericMessage>();
        while (true)
        {
            var uri = items.Count == 0 ? path : $"{path}{(path.Contains('?', StringComparison.Ordinal) ? '&' : '?')}skip={items.Count}";
            var page = await ReadListPage<T>(uri, ct).ConfigureAwait(false);
            if (!page.HasSucceeded(out var read) || read is null)
            {
                return page.PassUp<IReadOnlyList<T>>();
            }

            if (read.Skip is { } answered && answered != items.Count)
            {
                return Failure.From(ClientLog<ApiClientBase>.PageNotFromTheSkipAsked(Logger, "GET", RequestUri(uri), answered, items.Count));
            }

            items.AddRange(read.Items);
            leftOut.AddRange(read.LeftOut);
            if (!read.HasMore)
            {
                return Result<IReadOnlyList<T>>.Succeeded(items, [.. leftOut]);
            }

            if (read.Items.Count == 0)
            {
                return Failure.From(ClientLog<ApiClientBase>.PageDidNotAdvance(Logger, "GET", RequestUri(uri)));
            }
        }
    }

    /// <summary>
    /// Performs one GET request for a list endpoint and answers the one page it returns, whatever its <c>hasMore</c> says (FDW-8961).
    /// </summary>
    /// <remarks>
    /// For a call that states the page it wants, with a <c>skip</c> or <c>take</c> in its path: the caller chose the page, so no other is read. The answer is as
    /// <see cref="GetList{T}"/> gives for one page, the left-out members (FDW-8360) included.
    /// </remarks>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="path">The relative request path, with the page it asks for.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The items of that one page, or the failure of its read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<IReadOnlyList<T>>> GetPage<T>(string path, CancellationToken ct = default)
    {
        var page = await ReadListPage<T>(path, ct).ConfigureAwait(false);
        return page.HasSucceeded(out var read) && read is not null
            ? Result<IReadOnlyList<T>>.Succeeded(read.Items, [.. read.LeftOut])
            : page.PassUp<IReadOnlyList<T>>();
    }

    // One answer of a list endpoint: its items, whether it says another page follows, and the members it left out.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ListPageRead<T>>> ReadListPage<T>(string path, CancellationToken ct)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "GET", RequestUri(path));
        try
        {
            var response = await HttpClient.GetAsync(path, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return (await NonSuccessDetail("GET", path, response, ct).ConfigureAwait(false)).PassUp<ListPageRead<T>>();
            }

            using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);

            IReadOnlyList<T>? items;
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                items = doc.RootElement.Deserialize<IReadOnlyList<T>>(SharedJsonOptions);
            }
            else if (doc.RootElement.TryGetProperty("items", out var itemsElement))
            {
                items = itemsElement.Deserialize<IReadOnlyList<T>>(SharedJsonOptions);
            }
            else
            {
                return Failure.From(ClientLog<ApiClientBase>.ResponseShapeUnrecognized(Logger, "GET", RequestUri(path)));
            }

            // A streamed page writes its error after its items: the status was already 200 when the
            // server found it could not finish the page.
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind != JsonValueKind.Null)
            {
                return Failure.From(ClientLog<ApiClientBase>.PageEndedEarly(Logger, "GET", RequestUri(path), error.GetRawText()));
            }

            ClientLog<ApiClientBase>.RequestCompleted(Logger, "GET", RequestUri(path));
            return Result<ListPageRead<T>>.Succeeded(new ListPageRead<T>(items ?? [], HasMore(doc.RootElement), Skip(doc.RootElement), LeftOut(doc.RootElement)));
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "GET", path).PassUp<ListPageRead<T>>();

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "GET", RequestUri(path), ex.Message));
        }
        catch (JsonException ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.DeserializationFailed(Logger, ex, "GET", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "GET", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "GET", RequestUri(path), ex.Message));
        }
    }

    // What one answer of a list endpoint holds, for the read of a list that pages: its skip is what the page says it starts from.
    private sealed record ListPageRead<T>(IReadOnlyList<T> Items, bool HasMore, int? Skip, List<IGenericMessage> LeftOut);

    // The skip a page states it starts from; none for a flat array and for a page that states none.
    private static int? Skip(JsonElement answer)
        => answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("skip", out var skip) && skip.TryGetInt32(out var from) ? from : null;

    // An answer that is a page says whether another follows in its hasMore member; a flat array and a page that states none are the whole list.
    private static bool HasMore(JsonElement answer)
        => answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("hasMore", out var more) && more.ValueKind == JsonValueKind.True;

    private static readonly JsonSerializerOptions SharedJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    // The members a list answer states it could not compose (its leftOut member, FDW-8360), each carried on the success so a caller sees them; an answer that states
    // none, a flat array included, carries none.
    private static List<IGenericMessage> LeftOut(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("leftOut", out var leftOut))
            return [];

        var members = leftOut.Deserialize<IReadOnlyList<LeftOutListMember>>(SharedJsonOptions) ?? [];
        return [.. members.Select(member => new LeftOutListMemberMessage(member))];
    }

    /// <summary>
    /// Builds a coded failure for a non-success HTTP response, folding in the server's response
    /// body so the real reason survives to the caller, and carrying the actual status band so a
    /// caller downstream (a proxy endpoint, for instance) can answer with the status the server
    /// really sent instead of one fixed status for every kind of failure.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> NonSuccessDetail(string method, string path, HttpResponseMessage response, CancellationToken ct)
    {
        string detail;
        string? reason;
        string? upstreamReferenceId;
        string? upstreamCode;
        string? executionId;
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var document = ObjectBody(body, method, path);
            detail = string.IsNullOrWhiteSpace(body)
                ? $"status {(int)response.StatusCode}"
                : DescribeBody(document, body);
            // A problem body states its reason in "detail"; a refused trigger answers a body of its own that states it in "reason".
            reason = document is null ? null : StringOf(document.RootElement, "detail") is { } stated ? stated : StringOf(document.RootElement, "reason");
            upstreamReferenceId = document is null ? null : StringOf(document.RootElement, "referenceId");
            upstreamCode = document is null ? null : StringOf(document.RootElement, "code");
            executionId = document is null ? null : StringOf(document.RootElement, ResultDetailKeys.ExecutionId);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (IOException ex)
        {
            return ChainedNonSuccess(response, method, path, ex);
        }
        catch (HttpRequestException ex)
        {
            return ChainedNonSuccess(response, method, path, ex);
        }

        var code = ClientResultCodes.ByName(StatusCode(response.StatusCode));
        var details = ResultDetails.Create()
            .With("method", method).With("uri", RequestUri(path))
            .With("statusCode", (int)response.StatusCode).With("detail", detail).With("reason", reason)
            .With(ResultDetailKeys.UpstreamReferenceId, upstreamReferenceId).With(ResultDetailKeys.UpstreamCode, upstreamCode)
            .With(ResultDetailKeys.ExecutionId, executionId);
        return Failure.From(code, Logger, details);
    }

    // The body as a JSON object, or null when it is not one. Only text that starts with '{' can carry a problem body's detail or
    // title: plain text, an HTML page from a proxy and a bare JSON value are ordinary upstream answers that give no reason, so
    // they are recognised without parsing and without an exception. Text that starts like an object but does not parse is logged
    // and gives no reason either; the coded failure for the upstream's status is kept in every case.
    private JsonDocument? ObjectBody(string body, string method, string path)
    {
        if (!body.TrimStart().AsSpan().StartsWith('{'))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            ClientLog<ApiClientBase>.UpstreamBodyNotJson(Logger, ex, method, RequestUri(path), ex.Message);
            return null;
        }
    }

    // A property read as text only when it is text: an upstream that sends a number or an object there is not a reason, and
    // reading it as a string would throw.
    private static string? StringOf(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// Builds the coded non-success failure when reading the response body itself threw --
    /// the exception is chained as the inner result rather than folded into a string, so it
    /// survives on the result the same way any other caught exception does here.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result ChainedNonSuccess(HttpResponseMessage response, string method, string path, Exception ex)
    {
        var code = ClientResultCodes.ByName(StatusCode(response.StatusCode));
        var details = ResultDetails.Create()
            .With("method", method).With("uri", RequestUri(path))
            .With("statusCode", (int)response.StatusCode).With("detail", ex.Message);
        var inner = Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, method, RequestUri(path), ex.Message));
        return inner.Chain(code, Logger, details);
    }

    /// <summary>Answers a request the host did not send: the refusal's own code, details and status, with the exception that carried it as the cause.</summary>
    /// <param name="refusal">The refusal the exception carried.</param>
    /// <param name="ex">The exception the HTTP stack raised.</param>
    /// <param name="method">The HTTP method of the request.</param>
    /// <param name="path">The path of the request.</param>
    /// <returns>The refusal chained over the failure of the request; a cancel, or a refusal that states no code or details, is returned as it is.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Refused(Result refusal, HttpRequestException ex, string method, string path)
    {
        if (refusal.IsCancelled)
            return refusal;

        var cause = Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, method, RequestUri(path), ex.Message));
        return refusal is { Code: { } code, Details: { } details } ? cause.Chain(code, Logger, details) : refusal;
    }

    /// <summary>Names the <see cref="ClientResultCodes"/> option matching an HTTP status.</summary>
    /// <remarks>
    /// Only the bands this client has actually seen a downstream FDW host answer get their own
    /// name; everything else (an unrecognized 4xx, a 502) falls to UpstreamCallFailed, which is
    /// the single fixed status every non-success used to answer with. A 500 has its own name,
    /// UpstreamInternalError, because a host that relays it must answer 500 as the downstream did:
    /// answering 502 named the relaying host as the one that failed, and a browser behind a CDN
    /// then received the CDN's page in place of the downstream's problem body.
    /// </remarks>
    private static string StatusCode(System.Net.HttpStatusCode statusCode) => (int)statusCode switch
    {
        400 => "UpstreamRequestInvalid",
        401 => "UpstreamAuthenticationFailed",
        403 => "UpstreamForbidden",
        404 => "UpstreamResourceNotFound",
        409 => "UpstreamConflict",
        500 => "UpstreamInternalError",
        503 => "UpstreamUnavailable",
        504 => "UpstreamGatewayTimeout",
        _ => "UpstreamCallFailed",
    };

    /// <summary>
    /// Performs a POST request with a request body and deserializes the response.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<TResponse>> Post<TRequest, TResponse>(string path, TRequest request, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "POST", RequestUri(path));
        try
        {
            var response = await HttpClient.PostAsJsonAsync(path, request, ct).ConfigureAwait(false);
            ClientLog<ApiClientBase>.ResponseReceived(Logger, "POST", RequestUri(path), (int)response.StatusCode);

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<TResponse>(SharedJsonOptions, ct).ConfigureAwait(false);
                if (result is null)
                {
                    return Failure.From(ClientLog<ApiClientBase>.RequestNonSuccess(Logger, "POST", RequestUri(path), (int)response.StatusCode));
                }

                ClientLog<ApiClientBase>.RequestCompleted(Logger, "POST", RequestUri(path));
                return Result<TResponse>.Succeeded(result);
            }

            return (await NonSuccessDetail("POST", path, response, ct).ConfigureAwait(false)).PassUp<TResponse>();
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "POST", path).PassUp<TResponse>();

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
        catch (JsonException ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.DeserializationFailed(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "POST", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
    }

    /// <summary>
    /// Performs a POST request with a request body, returning success/failure without a response body.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result> Post<TRequest>(string path, TRequest request, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "POST", RequestUri(path));
        try
        {
            var response = await HttpClient.PostAsJsonAsync(path, request, ct).ConfigureAwait(false);
            ClientLog<ApiClientBase>.ResponseReceived(Logger, "POST", RequestUri(path), (int)response.StatusCode);

            if (response.IsSuccessStatusCode)
            {
                ClientLog<ApiClientBase>.RequestCompleted(Logger, "POST", RequestUri(path));
                return Result.Succeeded();
            }

            return await NonSuccessDetail("POST", path, response, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "POST", path);

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
        catch (JsonException ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.DeserializationFailed(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "POST", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
    }

    /// <summary>
    /// Performs a POST request without a request or response body.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result> Post(string path, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "POST", RequestUri(path));
        try
        {
            using var emptyContent = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            var response = await HttpClient.PostAsync(path, emptyContent, ct).ConfigureAwait(false);
            ClientLog<ApiClientBase>.ResponseReceived(Logger, "POST", RequestUri(path), (int)response.StatusCode);

            if (response.IsSuccessStatusCode)
            {
                ClientLog<ApiClientBase>.RequestCompleted(Logger, "POST", RequestUri(path));
                return Result.Succeeded();
            }

            return await NonSuccessDetail("POST", path, response, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "POST", path);

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "POST", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
    }

    /// <summary>
    /// Performs a POST request without a request body, deserializing the response.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<TResponse>> PostWithResponse<TResponse>(string path, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "POST", RequestUri(path));
        try
        {
            using var emptyContent = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            var response = await HttpClient.PostAsync(path, emptyContent, ct).ConfigureAwait(false);
            ClientLog<ApiClientBase>.ResponseReceived(Logger, "POST", RequestUri(path), (int)response.StatusCode);

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<TResponse>(SharedJsonOptions, ct).ConfigureAwait(false);
                if (result is null)
                {
                    return Failure.From(ClientLog<ApiClientBase>.RequestNonSuccess(Logger, "POST", RequestUri(path), (int)response.StatusCode));
                }

                ClientLog<ApiClientBase>.RequestCompleted(Logger, "POST", RequestUri(path));
                return Result<TResponse>.Succeeded(result);
            }

            return (await NonSuccessDetail("POST", path, response, ct).ConfigureAwait(false)).PassUp<TResponse>();
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "POST", path).PassUp<TResponse>();

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
        catch (JsonException ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.DeserializationFailed(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "POST", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "POST", RequestUri(path), ex.Message));
        }
    }

    /// <summary>
    /// Performs a PATCH request with a request body, returning success/failure without a response body.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result> Patch<TRequest>(string path, TRequest request, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "PATCH", RequestUri(path));
        try
        {
            var response = await HttpClient.PatchAsync(path, JsonContent.Create(request), ct).ConfigureAwait(false);
            ClientLog<ApiClientBase>.ResponseReceived(Logger, "PATCH", RequestUri(path), (int)response.StatusCode);

            if (response.IsSuccessStatusCode)
            {
                ClientLog<ApiClientBase>.RequestCompleted(Logger, "PATCH", RequestUri(path));
                return Result.Succeeded();
            }

            return await NonSuccessDetail("PATCH", path, response, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "PATCH", path);

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "PATCH", RequestUri(path), ex.Message));
        }
        catch (JsonException ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.DeserializationFailed(Logger, ex, "PATCH", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "PATCH", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "PATCH", RequestUri(path), ex.Message));
        }
    }

    /// <summary>
    /// Performs a PATCH request with a request body and deserializes the response.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<TResponse>> Patch<TRequest, TResponse>(string path, TRequest request, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "PATCH", RequestUri(path));
        try
        {
            var content = JsonContent.Create(request);
            var response = await HttpClient.PatchAsync(path, content, ct).ConfigureAwait(false);
            ClientLog<ApiClientBase>.ResponseReceived(Logger, "PATCH", RequestUri(path), (int)response.StatusCode);

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<TResponse>(SharedJsonOptions, ct).ConfigureAwait(false);
                if (result is null)
                {
                    return Failure.From(ClientLog<ApiClientBase>.RequestNonSuccess(Logger, "PATCH", RequestUri(path), (int)response.StatusCode));
                }

                ClientLog<ApiClientBase>.RequestCompleted(Logger, "PATCH", RequestUri(path));
                return Result<TResponse>.Succeeded(result);
            }

            return (await NonSuccessDetail("PATCH", path, response, ct).ConfigureAwait(false)).PassUp<TResponse>();
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "PATCH", path).PassUp<TResponse>();

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "PATCH", RequestUri(path), ex.Message));
        }
        catch (JsonException ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.DeserializationFailed(Logger, ex, "PATCH", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "PATCH", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "PATCH", RequestUri(path), ex.Message));
        }
    }

    /// <summary>
    /// Performs a DELETE request.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result> Delete(string path, CancellationToken ct = default)
    {
        ClientLog<ApiClientBase>.SendingRequest(Logger, "DELETE", RequestUri(path));
        try
        {
            var response = await HttpClient.DeleteAsync(path, ct).ConfigureAwait(false);
            ClientLog<ApiClientBase>.ResponseReceived(Logger, "DELETE", RequestUri(path), (int)response.StatusCode);

            if (response.IsSuccessStatusCode)
            {
                ClientLog<ApiClientBase>.RequestCompleted(Logger, "DELETE", RequestUri(path));
                return Result.Succeeded();
            }

            return await NonSuccessDetail("DELETE", path, response, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            // The host did not send the request (an address not allowed, a token not obtained): the refusal's own code and status, not the exception's text.
            if (RequestNotSentException.RefusalIn(ex) is { } refusal)
                return Refused(refusal, ex, "DELETE", path);

            return Failure.From(ClientLog<ApiClientBase>.HttpRequestFailed(Logger, ex, "DELETE", RequestUri(path), ex.Message));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled.From(ClientLog<ApiClientBase>.RequestCancelled(Logger, "DELETE", RequestUri(path)));
        }
        catch (Exception ex)
        {
            return Failure.From(ClientLog<ApiClientBase>.UnexpectedError(Logger, ex, "DELETE", RequestUri(path), ex.Message));
        }
    }

    /// <summary>Turns a response body into one readable sentence.</summary>
    /// <param name="document">The body parsed as a JSON object, or null when it is not one.</param>
    /// <param name="body">The raw response body.</param>
    /// <returns>The description.</returns>
    private static string DescribeBody(JsonDocument? document, string body)
    {
        if (document is not null)
        {
            var text = StringOf(document.RootElement, "detail");
            if (string.IsNullOrWhiteSpace(text))
            {
                text = StringOf(document.RootElement, "title");
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                return StringOf(document.RootElement, "code") is string codeText
                    ? $"{text} ({codeText})"
                    : text;
            }
        }

        return (body.Length > 500 ? body[..500] : body).Trim();
    }
}
