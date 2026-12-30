using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>An output whose rows are counted as the component writes them (FDW-7477).</summary>
internal sealed class CountingFlowOutput : IFlowOutput
{
    private readonly IFlowOutput _inner;
    private readonly CountingFlowPorts _counts;

    public CountingFlowOutput(IFlowOutput inner, CountingFlowPorts counts)
    {
        _inner = inner;
        _counts = counts;
    }

    public string Name => _inner.Name;

    public async Task Write(FlowBatch batch, CancellationToken cancellationToken = default)
    {
        await _inner.Write(batch, cancellationToken).ConfigureAwait(false);
        _counts.Wrote(_inner.Name, batch.Rows.Count);
    }
}
