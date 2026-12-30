using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Results;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// The rows of a source that does not filter, cut to the ones a filter keeps (FDW-10312). It owns the cursor and disposes it.
/// </summary>
/// <remarks>
/// The filter is in the source's names and is judged on the source's own values, before any rename or transformation, as a store would judge it. A record
/// that has no field the filter compares ends the read with a failure: judged as a missing value, it would drop every row and answer an empty set.
/// So does a record whose date carries a time zone offset where the filter's carries none, or the reverse (FDW-10361).
/// </remarks>
internal sealed class FilteredRecordSource : IRecordSource<DataRecord>
{
    private readonly IRecordSource<DataRecord> _cursor;
    private readonly IFilterNode _filter;
    private readonly string _dataSet;
    private readonly ILogger<FilteredRecordSource> _logger;
    private readonly List<string> _compared;

    /// <summary>Initializes a new instance of the <see cref="FilteredRecordSource"/> class.</summary>
    /// <param name="cursor">The source's cursor; owned from here on.</param>
    /// <param name="filter">The filter, in the source's names.</param>
    /// <param name="dataSet">The data set that is read, for the refusal.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    public FilteredRecordSource(IRecordSource<DataRecord> cursor, IFilterNode filter, string dataSet, ILogger<FilteredRecordSource> logger)
    {
        _cursor = cursor;
        _filter = filter;
        _dataSet = dataSet;
        _logger = logger;
        _compared = [.. FilterNodeKinds.Conditions(filter).Select(condition => condition.PropertyName).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc />
    public RecordSchema Schema => _cursor.Schema;

    /// <inheritdoc />
    public IEnumerable<Result<DataRecord>> Read() => Read(CancellationToken.None).ToBlockingEnumerable();

    /// <inheritdoc />
    public async IAsyncEnumerable<Result<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        RecordSchema? checkedSchema = null;
        await foreach (var record in _cursor.Read(cancellationToken).ConfigureAwait(false))
        {
            if (!record.HasSucceeded(out var read))
            {
                yield return record;
                yield break;
            }

            var row = BatchShapedRecordSource.Row(read);
            if (!ReferenceEquals(checkedSchema, read.Schema))
            {
                checkedSchema = read.Schema;
                if (_compared.Find(name => !row.ContainsKey(name)) is { } missing)
                {
                    yield return Failure.From(
                        DataServiceResultCodes.ByName("DataSetNotFilterable"), _logger,
                        ResultDetails.Create("dataSet", _dataSet, "reason", $"the rows of its source have no field '{missing}', which the filter compares"));
                    yield break;
                }
            }

            var matches = InMemoryQuery.Matches(row, _filter, _logger);
            if (!matches.HasSucceeded(out var isKept))
            {
                yield return matches.PassUp<DataRecord>();
                yield break;
            }

            if (isKept)
                yield return record;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _cursor.Dispose();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _cursor.DisposeAsync();
}
