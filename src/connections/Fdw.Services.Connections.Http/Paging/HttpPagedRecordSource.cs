using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions;
using Fdw.Services.Connections.Http.Abstractions.Results;
using Fdw.Services.Connections.Http.Logging;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Http.Paging;

/// <summary>
/// Reads an HTTP source's complete set as one stream of records (FDW-4938): it asks for a page, streams that page's rows as they arrive,
/// releases the response, and asks its paging plan for the next page, until the remote says it is done.
/// </summary>
/// <remarks>
/// <para>
/// Each page is read through the protocol's row reader for the container's format (<see cref="IHttpProtocol.TryOpenRecordSource"/>), so a
/// paged read and a single request agree about what a row is. Every page carries the filter and ordering of the translated query: the plan
/// writes only its own paging parameters, or follows the address the remote gives.
/// </para>
/// <para>
/// A failure ends the stream with that failure as its last item, never by stopping quietly: a request the remote refuses, a page that cannot
/// be read, and every stop the plan makes (a page larger than asked, a repeated or malformed next link, too many pages). Rows already read are
/// not taken back, so a consumer treats the stream as failed. A container that declares no fields is refused before the first request.
/// </para>
/// <para>
/// Only one page is held at a time. A style that reads the page body for its next link or token (<see cref="HttpPagingPlan.ReadsBody"/>) keeps
/// that page's bytes, which the JSON reader parses whole anyway; any other style streams the body.
/// </para>
/// </remarks>
public sealed class HttpPagedRecordSource : IRecordSource<DataRecord>
{
    private readonly HttpClient _client;
    private readonly HttpRequestMessage _query;
    private readonly IHttpProtocol _protocol;
    private readonly IStorageContainer _container;
    private readonly IReadOnlyList<IDataField> _fields;
    private readonly HttpPagingPlan _plan;
    private readonly ILogger<HttpPagedRecordSource> _logger;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="HttpPagedRecordSource"/> class.</summary>
    /// <param name="client">The connection's client; the connection owns it.</param>
    /// <param name="query">The translated query, carrying no paging of its own. This source owns and disposes it.</param>
    /// <param name="protocol">The connection's protocol, whose row reader reads each page.</param>
    /// <param name="container">The container read, with its format and the format's choices.</param>
    /// <param name="fields">The container's fields, the records' schema.</param>
    /// <param name="plan">The read's paging plan.</param>
    /// <param name="logger">The logger; none logs nothing.</param>
    public HttpPagedRecordSource(
        HttpClient client,
        HttpRequestMessage query,
        IHttpProtocol protocol,
        IStorageContainer container,
        IReadOnlyList<IDataField> fields,
        HttpPagingPlan plan,
        ILogger<HttpPagedRecordSource>? logger)
    {
        _client = client;
        _query = query;
        _protocol = protocol;
        _container = container;
        _fields = fields;
        _plan = plan;
        _logger = logger ?? NullLogger<HttpPagedRecordSource>.Instance;
        Schema = new RecordSchema(fields);
    }

    /// <inheritdoc/>
    public RecordSchema Schema { get; }

    /// <inheritdoc/>
    /// <remarks>Reads the same pages as the asynchronous read, waiting on each request.</remarks>
    public IEnumerable<Result<DataRecord>> Read() => Read(CancellationToken.None).ToBlockingEnumerable();

    /// <inheritdoc/>
    public async IAsyncEnumerable<Result<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_plan.Take == 0)
            yield break;

        if (_fields.Count == 0)
        {
            yield return Failure.From(HttpPagingLog<HttpPagedRecordSource>.ContainerFieldsNotDeclared(_logger, _plan.ConnectionName, _container.Name));
            yield break;
        }

        HttpPagingLog<HttpPagedRecordSource>.ReadingPaged(_logger, _plan.ConnectionName, _plan.Style, _plan.PageSize, _plan.MaxPages);
        var read = new ReadState();
        var address = (Uri?)_plan.FirstPage(_query.RequestUri!);
        while (address is not null && !read.Ended)
        {
            read.Page++;
            await foreach (var record in ReadPage(Absolute(address), read, cancellationToken).ConfigureAwait(false))
                yield return record;
            address = read.Next;
        }

        if (!read.Failed)
            HttpPagingLog<HttpPagedRecordSource>.ReadComplete(_logger, _plan.ConnectionName, read.Page, read.Taken);
    }

    // One page: asked for, its rows streamed (less the rows the read drops itself, up to the rows it takes), then released before the next
    // page's address is asked of the plan. A failure is the page's last item and ends the read.
    private async IAsyncEnumerable<Result<DataRecord>> ReadPage(Uri address, ReadState read, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        read.Next = null;
        HttpPagingLog<HttpPagedRecordSource>.RequestingPage(_logger, _plan.ConnectionName, read.Page, address.AbsoluteUri);
        var sent = await Send(read.Page, address, cancellationToken).ConfigureAwait(false);
        // Not a success: a failure or a cancel, each passed up whole and ending the read; a cancel has no response to read (FDW-6064).
        if (!sent.HasSucceeded(out var sentValue))
        {
            yield return read.Fail(sent.PassUp<DataRecord>());
            yield break;
        }

        using var response = sentValue!;
        byte[] body = _plan.ReadsBody ? await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false) : [];
        var content = _plan.ReadsBody ? new MemoryStream(body, writable: false) : await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var contentScope = content.ConfigureAwait(false);

        var opened = _protocol.TryOpenRecordSource(_container, content, _fields, _logger);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is null)
        {
            yield return read.Fail(NotOpened(opened));
            yield break;
        }

        var rows = 0;
        await using (openedValue.ConfigureAwait(false))
        {
            await foreach (var record in openedValue.Read(cancellationToken).ConfigureAwait(false))
            {
                if (!record.HasSucceeded(out _))
                {
                    yield return read.Fail(record);
                    yield break;
                }

                rows++;
                if (read.Drops(_plan.SkipHere))
                    continue;

                yield return record;
                if (read.Keeps(_plan.Take))
                    yield break;
            }
        }

        var next = _plan.Next(new HttpPageOutcome(read.Page, address, rows, response.Headers, body));
        if (!next.HasSucceeded(out var nextValue))
            yield return read.Fail(next.PassUp<DataRecord>());
        else
            read.Next = nextValue;
    }

    [ReturnsResultCodes(91003, 91010)]
    [ReturnsCodesOfArgument(nameof(opened))]
    private Result<DataRecord> NotOpened(Result<IRecordSource<DataRecord>?> opened)
        => !opened.HasSucceeded(out _)
            ? opened.PassUp<DataRecord>()
            : Failure.From(HttpResultCodes.ByName("ResponseRowExtractionFailed"), _logger, ResultDetails.Create().With("ErrorMessage", $"No row source reader available for format '{_container.Format?.Name}'."));

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _query.Dispose();
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    // A relative page address is relative to the connection's base address, as the translated query's is.
    private Uri Absolute(Uri address)
        => address.IsAbsoluteUri || _client.BaseAddress is null ? address : new Uri(_client.BaseAddress, address);

    // The first page is the translated query itself, so a body it carries (a single-response read) goes with it; every later page is a GET
    // of the same method and headers at the plan's address, which a paging style only ever writes into the address.
    [ReturnsResultCodes(70000, 71003, 111000)]
    private async Task<Result<HttpResponseMessage>> Send(int page, Uri address, CancellationToken cancellationToken)
    {
        HttpRequestMessage request;
        if (page == 1)
        {
            _query.RequestUri = address;
            request = _query;
        }
        else
        {
            request = new HttpRequestMessage(_query.Method, address);
            foreach (var header in _query.Headers)
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        try
        {
            var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return Result<HttpResponseMessage>.Succeeded(response);

            using (response)
            {
                return Failure.From(HttpResultCodes.ByName("HttpErrorResponse"), _logger, ResultDetails.Create(
                        "StatusCode", (int)response.StatusCode,
                        "ReasonPhrase", response.ReasonPhrase ?? string.Empty,
                        "ErrorContent", await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))
                        .With("Page", page));
            }
        }
        catch (HttpRequestException ex) when (RequestNotSentException.RefusalIn(ex) is { } refusal)
        {
            return refusal.PassUp<HttpResponseMessage>();
        }
        catch (HttpRequestException ex)
        {
            return Failure.From(HttpResultCodes.ByName("RequestFailed"), _logger, ResultDetails.Create().With("Page", page).With("ErrorMessage", ex.Message));
        }
        // The caller's own cancel is a cancel, not a failure (FDW-6064); a cancel the client raised while the caller's token is live is its
        // own timeout and stays RequestTimeout.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Cancelled.From(HttpResultCodes.ByName("RequestCancelled"), ResultDetails.Create().With("Page", page)).ToResult<HttpResponseMessage>();
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure.From(HttpResultCodes.ByName("RequestTimeout"), _logger);
        }
        finally
        {
            if (page > 1)
                request.Dispose();
        }
    }

    // Where one read stands across its pages: the page it is on, the rows it has dropped and kept, the next page's address, and whether it
    // has ended (its rows all taken, or a failure).
    private sealed class ReadState
    {
        private int _dropped;

        public int Page { get; set; }

        public long Taken { get; private set; }

        public Uri? Next { get; set; }

        public bool Failed { get; private set; }

        public bool Done { get; private set; }

        public bool Ended => Failed || Done;

        [ReturnsResultCodes]
        [ReturnsCodesOfArgument(nameof(failure))]
        public Result<DataRecord> Fail(Result<DataRecord> failure)
        {
            Failed = true;
            return failure;
        }

        // Whether this row is one the read drops itself, before the rows it returns.
        public bool Drops(int skipHere)
        {
            if (_dropped >= skipHere)
                return false;
            _dropped++;
            return true;
        }

        // Counts a row returned, and whether it was the last the read takes.
        public bool Keeps(int? take)
        {
            Taken++;
            Done = take is int most && Taken >= most;
            return Done;
        }
    }
}
