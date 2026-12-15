using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Graphs.Tests;

/// <summary>A stable read that cancels its caller as its read begins, then waits on the cancel: a cancel that lands inside a step, with no timer to decide when.</summary>
internal sealed class CancellingRecordSource(CancellationTokenSource caller) : IRecordSource<DataRecord>
{
    /// <inheritdoc />
    public RecordSchema Schema { get; } = new([]);

    /// <inheritdoc />
    public IEnumerable<IGenericResult<DataRecord>> Read() => [];

    /// <inheritdoc />
    public async IAsyncEnumerable<IGenericResult<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await caller.CancelAsync().ConfigureAwait(false);
        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        yield break;
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
