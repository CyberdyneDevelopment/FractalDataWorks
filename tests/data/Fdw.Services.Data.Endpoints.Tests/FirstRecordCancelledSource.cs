using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>An opened source whose first record is a cancel.</summary>
internal sealed class FirstRecordCancelledSource : IRecordSource<DataRecord>
{
    /// <inheritdoc />
    public RecordSchema Schema { get; } = new([]);

    /// <summary>Gets a value indicating whether the source was disposed.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public IEnumerable<Result<DataRecord>> Read() => [Cancels.Of<DataRecord>()];

    /// <inheritdoc />
    public async IAsyncEnumerable<Result<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        yield return Cancels.Of<DataRecord>();
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
