using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Runtime;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// A data set's rows as a record source, read through <see cref="DataSetQuery"/> (FDW-1075): from one open query when the data set streams, else page by page.
/// </summary>
/// <remarks>
/// <para>
/// A streamed response reads the data set the same way a page of it is read: the read gate, the strategy's renames,
/// transformations and calculated fields, and only the declared fields. Each record carries the declared fields in
/// ordinal order; a field a row does not carry is null in that record.
/// </para>
/// <para>
/// The rows come in the order of the data set's key fields. Pages need it, because only an order that identifies each row reads
/// every row exactly once across them, and a stream follows it too, so both answer the same file. A data set that declares no key
/// field is refused, and says so, rather than read in an order that could repeat or drop rows between pages. A kind that does not
/// page in the store builds its whole set for any page of it, so it is read once, in one page.
/// </para>
/// </remarks>
public sealed class DataSetRecordSource : IRecordSource<DataRecord>
{
    private readonly DataSetQuery _query;
    private readonly IDataSetImplementationConfiguration _dataSet;
    private readonly List<QuerySort> _order;
    private readonly int _pageSize;
    private readonly int _rowCap;

    private DataSetRecordSource(
        DataSetQuery query, IDataSetImplementationConfiguration dataSet, RecordSchema schema, List<QuerySort> order, int pageSize, int rowCap)
    {
        _query = query;
        _dataSet = dataSet;
        Schema = schema;
        _order = order;
        _pageSize = pageSize;
        _rowCap = rowCap;
    }

    /// <inheritdoc />
    public RecordSchema Schema { get; }

    /// <summary>Opens a data set's rows for reading, or refuses a data set that cannot be read page by page.</summary>
    /// <param name="query">The read every page goes through.</param>
    /// <param name="dataSet">The data set, already resolved as the caller.</param>
    /// <param name="pageSize">The rows read per page, resolved from the paging settings.</param>
    /// <param name="rowCap">The most rows a read that filters or sorts on a calculated field may read (FDW-1045).</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The record source, or the refusal the caller is answered with.</returns>
    [ReturnsResultCodes(20003)]
    public static Result<IRecordSource<DataRecord>> Open(
        DataSetQuery query, IDataSetImplementationConfiguration dataSet, int pageSize, int rowCap, ILogger logger)
    {
        var declared = dataSet.Fields.Where(f => f.IsCurrent && !f.IsDeleted).OrderBy(f => f.Ordinal).ToList();
        var order = declared
            .Where(f => f.IsKey && !f.IsCalculated)
            .Select(f => new QuerySort { Field = f.Name, Direction = "Ascending" })
            .ToList();
        if (order.Count == 0)
            return new DataQueryRefusals(dataSet.Name, logger).Invalid<IRecordSource<DataRecord>>(
                "a data set is streamed page by page in the order of its key fields, and it declares none; mark the field or fields that identify a row as keys");

        var schema = new RecordSchema([.. declared.Select(f => (Fdw.Data.Abstractions.IDataField)new DataSetRuntimeField(f))]);
        return Result<IRecordSource<DataRecord>>.Succeeded(new DataSetRecordSource(query, dataSet, schema, order, DataQueryStream.BatchOf(dataSet, pageSize), rowCap));
    }

    /// <inheritdoc />
    public IEnumerable<Result<DataRecord>> Read() => Read(CancellationToken.None).ToBlockingEnumerable();

    /// <inheritdoc />
    public async IAsyncEnumerable<Result<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var opened = await _query.Stream(_dataSet, Request(0), _rowCap, DataSetQuery.Unscoped, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var stream))
        {
            yield return opened.PassUp<DataRecord>();
            yield break;
        }

        await foreach (var record in (stream is null ? Paged(cancellationToken) : Streamed(stream, cancellationToken)).ConfigureAwait(false))
            yield return record;
    }

    private DataQueryRequest Request(int skip) => new() { DataSetName = _dataSet.Name, Skip = skip, Take = _pageSize, Sort = [.. _order] };

    private async IAsyncEnumerable<Result<DataRecord>> Streamed(
        DataSetRowStream stream, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using (stream.ConfigureAwait(false))
        {
            var rows = stream.First;
            while (rows is not null)
            {
                foreach (var row in rows)
                    yield return Result<DataRecord>.Succeeded(Record(row));

                var next = await stream.Next(cancellationToken).ConfigureAwait(false);
                if (!next.HasSucceeded(out rows))
                {
                    yield return next.PassUp<DataRecord>();
                    yield break;
                }
            }
        }
    }

    private async IAsyncEnumerable<Result<DataRecord>> Paged([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var skip = 0;
        while (true)
        {
            var request = Request(skip);
            var page = await _query.Run(_dataSet, request, _pageSize, _rowCap, DataSetQuery.Unscoped, cancellationToken).ConfigureAwait(false);
            if (!page.HasSucceeded(out var pageValue))
            {
                yield return page.PassUp<DataRecord>();
                yield break;
            }

            var read = pageValue!;
            foreach (var row in read.Rows)
                yield return Result<DataRecord>.Succeeded(Record(row));

            if (!read.HasMoreRows)
                yield break;

            skip += _pageSize;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DataRecord Record(IReadOnlyDictionary<string, object?> row)
    {
        var values = new object?[Schema.FieldCount];
        for (var i = 0; i < values.Length; i++)
            values[i] = row.TryGetValue(Schema.GetFieldName(i), out var value) ? value : null;

        return new DataRecord(Schema, values);
    }
}
