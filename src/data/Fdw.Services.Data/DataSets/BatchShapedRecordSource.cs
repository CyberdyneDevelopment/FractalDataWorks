using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data;

/// <summary>
/// A source's cursor shaped into a data set's records a batch at a time (FDW-4911): each batch of the source's rows goes through the same
/// shaping a page of the data set goes through, so a streamed row and a paged row are the same row. It owns the cursor and disposes it.
/// </summary>
internal sealed class BatchShapedRecordSource : IRecordSource<DataRecord>, IDataSetRowBatches
{
    private readonly IRecordSource<DataRecord> _cursor;
    private readonly Func<List<Dictionary<string, object?>>, CancellationToken, Task<Result<IEnumerable<Dictionary<string, object?>>>>> _shape;
    private readonly int _batchSize;

    /// <summary>Initializes a new instance of the <see cref="BatchShapedRecordSource"/> class.</summary>
    /// <param name="schema">The data set's fields: what every record carries.</param>
    /// <param name="cursor">The source's cursor, its records under the source's names; owned from here on.</param>
    /// <param name="shape">Shapes one batch of the source's rows into the data set's rows.</param>
    /// <param name="batchSize">How many rows are shaped together; at least one.</param>
    public BatchShapedRecordSource(
        RecordSchema schema,
        IRecordSource<DataRecord> cursor,
        Func<List<Dictionary<string, object?>>, CancellationToken, Task<Result<IEnumerable<Dictionary<string, object?>>>>> shape,
        int batchSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        Schema = schema;
        _cursor = cursor;
        _shape = shape;
        _batchSize = batchSize;
    }

    /// <inheritdoc />
    public RecordSchema Schema { get; }

    /// <inheritdoc />
    public bool Continues { get; init; }

    /// <inheritdoc />
    public IEnumerable<Result<DataRecord>> Read() => Read(CancellationToken.None).ToBlockingEnumerable();

    /// <inheritdoc />
    public async IAsyncEnumerable<Result<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var batch in Batches(cancellationToken).ConfigureAwait(false))
        {
            if (!batch.HasSucceeded(out var rows) || rows is null)
            {
                yield return batch.PassUp<DataRecord>();
                yield break;
            }

            foreach (var row in rows)
                yield return Result<DataRecord>.Succeeded(RowListRecordSource.Record(Schema, row));
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<Result<IReadOnlyList<Dictionary<string, object?>>>> Batches([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var batch = new List<Dictionary<string, object?>>(_batchSize);
        await foreach (var record in _cursor.Read(cancellationToken).ConfigureAwait(false))
        {
            if (!record.HasSucceeded(out var recordValue))
            {
                yield return record.PassUp<IReadOnlyList<Dictionary<string, object?>>>();
                yield break;
            }

            batch.Add(Row(recordValue));
            if (batch.Count < _batchSize)
                continue;

            var shaped = await Shape(batch, cancellationToken).ConfigureAwait(false);
            if (!shaped.IsSuccess)
            {
                yield return shaped.PassUp<IReadOnlyList<Dictionary<string, object?>>>();
                yield break;
            }

            yield return shaped;
            batch = new List<Dictionary<string, object?>>(_batchSize);
        }

        if (batch.Count > 0)
            yield return await Shape(batch, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => _cursor.Dispose();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _cursor.DisposeAsync();

    /// <summary>What a kind's stream answers with: the rows it opened, or that it cannot be streamed, or why it failed.</summary>
    /// <param name="opened">What opening the rows gave.</param>
    /// <returns>The same answer, as a record source.</returns>
    [ReturnsCodesOfArgument(nameof(opened))]
    [ReturnsResultCodes(91010)]
    internal static Result<IRecordSource<DataRecord>?> AsRecordSource(Result<BatchShapedRecordSource?> opened)
    {
        if (!opened.HasSucceeded(out var rows))
            return opened.PassUp<IRecordSource<DataRecord>?>();

        return rows is null ? Result<IRecordSource<DataRecord>?>.NoValue() : Result<IRecordSource<DataRecord>?>.Succeeded(rows);
    }

    /// <summary>A record as the row a data set shapes: its values by field name, without regard to case.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The row.</returns>
    internal static Dictionary<string, object?> Row(DataRecord record)
    {
        var row = new Dictionary<string, object?>(record.FieldCount, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < record.FieldCount; i++)
            row[record.Schema.GetFieldName(i)] = record[i];

        return row;
    }

    // A batch that fails to shape ends the stream with its failure; nothing of it goes out.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> Shape(List<Dictionary<string, object?>> batch, CancellationToken cancellationToken)
    {
        var shaped = await _shape(batch, cancellationToken).ConfigureAwait(false);
        return !shaped.HasSucceeded(out var rows) || rows is null
            ? shaped.PassUp<IReadOnlyList<Dictionary<string, object?>>>()
            : Result<IReadOnlyList<Dictionary<string, object?>>>.Succeeded([.. rows]);
    }
}
