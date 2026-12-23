using System.Runtime.CompilerServices;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Moq;

namespace Fdw.Testing.DataTests.Tests;

/// <summary>A record source over rows held in the test.</summary>
internal sealed class RowsRecordSource(IReadOnlyList<string> fields, IReadOnlyList<object?[]> rows) : IRecordSource<DataRecord>
{
    /// <summary>A source of a number of rows with the one field Id.</summary>
    public RowsRecordSource(int rows)
        : this(["Id"], [.. Enumerable.Range(0, rows).Select(row => new object?[] { row })]) { }

    public RecordSchema Schema { get; } = new([.. fields.Select(name => Mock.Of<IDataField>(field => field.Name == name))]);

    public IEnumerable<IGenericResult<DataRecord>> Read() =>
        rows.Select(row => GenericResult<DataRecord>.Success(new DataRecord(Schema, row)));

    public async IAsyncEnumerable<IGenericResult<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var record in Read())
        {
            await Task.Yield();
            yield return record;
        }
    }

    public void Dispose()
    {
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
