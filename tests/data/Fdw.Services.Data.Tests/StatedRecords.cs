using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Data.RowSources.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: a record source that answers the results it is given, in order, and nothing else: the records of a source a federated read opens,
/// or a stream that ends in the caller's cancel.
/// </summary>
internal sealed class StatedRecords(params Result<DataRecord>[] answers) : IRecordSource<DataRecord>
{
    /// <inheritdoc />
    public RecordSchema Schema { get; } = new([]);

    /// <inheritdoc />
    public IEnumerable<Result<DataRecord>> Read() => answers;

    /// <inheritdoc />
    public async IAsyncEnumerable<Result<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var answer in answers)
        {
            await Task.Yield();
            // A stated cancel is the source's own answer to a cancelled caller.
            if (!answer.IsCancelled)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            yield return answer;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
