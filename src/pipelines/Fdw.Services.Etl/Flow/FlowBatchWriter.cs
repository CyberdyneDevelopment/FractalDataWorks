using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// Collects the rows a component builds and writes them to an output node in batches of a stated size (FDW-1386).
/// </summary>
internal sealed class FlowBatchWriter
{
    private readonly IFlowOutput _output;
    private readonly int _batchSize;
    private List<IDictionary<string, object?>> _rows;

    /// <summary>Initializes a new instance of the <see cref="FlowBatchWriter"/> class.</summary>
    /// <param name="output">The output node.</param>
    /// <param name="batchSize">How many rows go in a batch; at least one.</param>
    public FlowBatchWriter(IFlowOutput output, int batchSize)
    {
        _output = output;
        _batchSize = batchSize;
        _rows = new List<IDictionary<string, object?>>(batchSize);
    }

    /// <summary>Adds a row; the batch is written when it is full.</summary>
    /// <param name="row">The row.</param>
    /// <param name="cancellationToken">Cancels a write that is waiting on a full link.</param>
    /// <returns>A task that completes when the row is held or its batch is written.</returns>
    public async Task Add(IDictionary<string, object?> row, CancellationToken cancellationToken = default)
    {
        _rows.Add(row);
        if (_rows.Count >= _batchSize)
        {
            await Send(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the rows still held.</summary>
    /// <param name="cancellationToken">Cancels a write that is waiting on a full link.</param>
    /// <returns>Success.</returns>
    [ReturnsResultCodes]
    public async Task<Result> Flush(CancellationToken cancellationToken = default)
    {
        if (_rows.Count > 0)
        {
            await Send(cancellationToken).ConfigureAwait(false);
        }

        return Result.Succeeded();
    }

    private async Task Send(CancellationToken cancellationToken)
    {
        var batch = new FlowBatch(_rows);
        _rows = new List<IDictionary<string, object?>>(_batchSize);
        await _output.Write(batch, cancellationToken).ConfigureAwait(false);
    }
}
