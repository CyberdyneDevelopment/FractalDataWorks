using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>An input whose rows are counted as the component reads them (FDW-7477).</summary>
internal sealed class CountingFlowInput : IFlowInput
{
    private readonly IFlowInput _inner;
    private readonly CountingFlowPorts _counts;

    public CountingFlowInput(IFlowInput inner, CountingFlowPorts counts)
    {
        _inner = inner;
        _counts = counts;
    }

    public string Name => _inner.Name;

    public async Task<FlowBatch?> Read(CancellationToken cancellationToken = default)
    {
        var batch = await _inner.Read(cancellationToken).ConfigureAwait(false);
        if (batch is not null)
        {
            _counts.Read(batch.Rows.Count);
        }

        return batch;
    }
}
