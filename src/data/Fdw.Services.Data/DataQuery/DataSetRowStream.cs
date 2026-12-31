using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Every row a data query keeps, from one open query at a time: what <see cref="DataSetQuery"/> reads when the data set streams.</summary>
/// <remarks>
/// <para>
/// The first batch is read when it is opened, so a read that cannot start says so before anything is written. What the source throws after that is a
/// failure like any other, never an exception to the reader. A cancelled read is the one exception that goes on.
/// </para>
/// <para>
/// A query of a database can hold locks until its last row is taken, and the caller takes the rows at their own pace. So a query that has been open for
/// the longest time is closed as soon as no batch is being read, also while the caller takes no rows, and the next batch opens a new one at the row
/// reached. The order identifies each row, as it does for pages.
/// </para>
/// </remarks>
internal sealed class DataSetRowStream : IAsyncDisposable
{
    private readonly Func<int, CancellationToken, Task<Result<IDataSetRowBatches?>>> _open;
    private readonly Reading _reading;
    private readonly ILogger<DataSetRowStream> _logger;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Timer _overdue;

    private IDataSetRowBatches? _source;
    private IAsyncEnumerator<Result<IReadOnlyList<Dictionary<string, object?>>>>? _batches;
    private int _reached;
    private int _toPass;
    private long _openSince;
    private TimeSpan _longestOpen;
    private bool _ended;
    private bool _disposed;

    private DataSetRowStream(
        Func<int, CancellationToken, Task<Result<IDataSetRowBatches?>>> open, Reading reading, ILogger<DataSetRowStream> logger)
    {
        _open = open;
        _reading = reading;
        _reached = reading.Skip;
        _logger = logger;
        _overdue = new Timer(static stream => _ = ((DataSetRowStream)stream!).CloseWhenIdle(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>What is read: the data set, the columns a row is cut down to, the rows passed over first, and how long one query may stay open.</summary>
    /// <param name="DataSetName">The data set.</param>
    /// <param name="Columns">The columns a row is cut down to.</param>
    /// <param name="Skip">How many rows are passed over before the first one handed out.</param>
    /// <param name="LongestOpen">How long one query of a database may stay open.</param>
    internal sealed record Reading(string DataSetName, IReadOnlyList<DataQueryColumnDto> Columns, int Skip, TimeSpan LongestOpen);

    /// <summary>Gets the columns every row carries.</summary>
    public IReadOnlyList<DataQueryColumnDto> Columns => _reading.Columns;

    /// <summary>Gets the first batch, or null when the query kept no row.</summary>
    public IReadOnlyList<IReadOnlyDictionary<string, object?>>? First { get; private set; }

    /// <summary>Opens the query and reads its first batch; one that fails is closed again.</summary>
    /// <param name="open">Opens the rows, given how many are passed over; null when the data set does not stream.</param>
    /// <param name="reading">What is read.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the whole read.</param>
    /// <returns>The stream the caller disposes, None when the data set does not stream, or why it did not start.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(open))]
    public static async Task<Result<DataSetRowStream?>> Start(
        Func<int, CancellationToken, Task<Result<IDataSetRowBatches?>>> open, Reading reading, ILogger<DataSetRowStream> logger, CancellationToken cancellationToken)
    {
        var stream = new DataSetRowStream(open, reading, logger);
        var started = false;
        try
        {
            var opened = await stream.Open(cancellationToken).ConfigureAwait(false);
            if (!opened.HasSucceeded(out var streams))
                return opened.PassUp<DataSetRowStream?>();

            if (!streams)
                return Result<DataSetRowStream?>.NoValue();

            var first = await stream.Next(cancellationToken).ConfigureAwait(false);
            if (!first.HasSucceeded(out var rows))
                return first.PassUp<DataSetRowStream?>();

            stream.First = rows;
            started = true;
            return Result<DataSetRowStream?>.Succeeded(stream);
        }
        finally
        {
            if (!started)
                await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Reads the next batch that holds a row.</summary>
    /// <param name="cancellationToken">The token the read was started with; a query opened here is cancelled by it as well.</param>
    /// <returns>The rows, None at the end, or a failure or a cancel, which ends the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>?>> Next(CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_ended)
                return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>?>.NoValue();

            if (_batches is null)
            {
                var opened = await Open(cancellationToken).ConfigureAwait(false);
                if (!opened.HasSucceeded(out var streams) || !streams)
                    return Stopped(opened);
            }

            var read = await Read(cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var rows) || rows is null)
                _ended = true;

            if (_ended || Overdue())
                await Close().ConfigureAwait(false);

            return read;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A store's client may answer a cancel with an error of its own; the caller's going away stays a cancel.
            cancellationToken.ThrowIfCancellationRequested();
            _ended = true;
            return Failure.From(DataSetRowStreamLog<DataSetRowStream>.StreamThrew(_logger, ex, _reading.DataSetName));
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        // The timer's last work has begun or will not, so whatever still holds the gate gives it back.
        _disposed = true;
        await _overdue.DisposeAsync().ConfigureAwait(false);
        await _oneAtATime.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        _ended = true;
        await Close().ConfigureAwait(false);
        _oneAtATime.Dispose();
    }

    // Opens a query at the row reached; false when the data set does not stream.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> Open(CancellationToken cancellationToken)
    {
        var asked = Stopwatch.GetTimestamp();
        try
        {
            var opened = await _open(_reached, cancellationToken).ConfigureAwait(false);
            if (!opened.HasSucceeded(out var source))
                return opened.PassUp<bool>();

            if (source is null)
                return Result<bool>.Succeeded(false);

            _source = source;
            _toPass = source.Continues ? 0 : _reached;
            _batches = source.Batches(cancellationToken).GetAsyncEnumerator(cancellationToken);
            _openSince = asked;
            _longestOpen = TimeSpan.Zero;
            return Result<bool>.Succeeded(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failure.From(DataSetRowStreamLog<DataSetRowStream>.StreamThrew(_logger, ex, _reading.DataSetName));
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>?>> Read(CancellationToken cancellationToken)
    {
        while (await _batches!.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = _batches.Current;
            if (!batch.HasSucceeded(out var rows))
                return batch.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>?>();

            // None ends a read as whole, so a batch that is not there is a failure.
            if (rows is null)
                return Failure.From(DataSetRowStreamLog<DataSetRowStream>.BatchMissing(_logger, _reading.DataSetName));

            Answered();
            var passed = Math.Min(_toPass, rows.Count);
            _toPass -= passed;
            _reached += rows.Count - passed;
            if (passed < rows.Count)
                return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>?>.Succeeded(
                    [.. rows.Skip(passed).Select(row => DataSetQuery.Declared(row, Columns))]);
        }

        return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>?>.NoValue();
    }

    // The first rows of a query are there: from now on it may stay open for the longest time, or for as long as it took to answer if that is longer.
    private void Answered()
    {
        if (_longestOpen > TimeSpan.Zero || _source is not { Continues: true })
            return;

        var took = Stopwatch.GetElapsedTime(_openSince);
        _openSince = Stopwatch.GetTimestamp();
        if (_reading.LongestOpen <= TimeSpan.Zero)
            return;

        _longestOpen = took > _reading.LongestOpen ? took : _reading.LongestOpen;
        _overdue.Change(_longestOpen, TimeSpan.FromSeconds(1));
    }

    private bool Overdue() => _source is { Continues: true } && Stopwatch.GetElapsedTime(_openSince) >= _longestOpen;

    // The timer's work. While a batch is being read it does nothing: the reader closes the query itself after the batch, or the timer finds it a second later.
    [RunsToCompletion("A stop would leave a query open, with the locks it holds.")]
    private async Task CloseWhenIdle()
    {
        if (!await _oneAtATime.WaitAsync(TimeSpan.Zero, CancellationToken.None).ConfigureAwait(false))
            return;

        try
        {
            if (!_ended && Overdue())
                await Close().ConfigureAwait(false);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    [RunsToCompletion("A stop would leave a query open, with the locks it holds.")]
    private async Task Close()
    {
        var (source, batches) = (_source, _batches);
        (_source, _batches) = (null, null);
        if (source is null || batches is null)
            return;

        try
        {
            await batches.DisposeAsync().ConfigureAwait(false);
            await source.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DataSetRowStreamLog<DataSetRowStream>.CloseThrew(_logger, ex, _reading.DataSetName);
        }

        if (_ended)
            return;

        _overdue.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        DataSetRowStreamLog<DataSetRowStream>.ClosedForNow(_logger, _reading.DataSetName, _reached);
    }

    // A query that could be opened once and now cannot ends the read: the rows so far are not all of them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(opened))]
    private Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>?> Stopped(Result<bool> opened)
    {
        _ended = true;
        return opened.IsSuccess
            ? Failure.From(DataSetRowStreamLog<DataSetRowStream>.NoLongerStreams(_logger, _reading.DataSetName))
            : opened.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>?>();
    }
}
