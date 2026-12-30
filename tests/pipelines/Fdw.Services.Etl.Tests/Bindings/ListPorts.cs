using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Tests.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The ports of a component run on its own: its input gives the stated number of rows once, and what it writes is dropped.</summary>
internal sealed class ListPorts(int rows) : IFlowPorts
{
    public IFlowInput Input(string name) => new Given(name, rows);

    public IFlowOutput Output(string name) => new Dropped(name);

    private sealed class Given(string name, int rows) : IFlowInput
    {
        private bool _given;

        public string Name { get; } = name;

        public Task<FlowBatch?> Read(CancellationToken cancellationToken = default)
        {
            if (_given)
            {
                return Task.FromResult<FlowBatch?>(null);
            }

            _given = true;
            var batch = new List<IDictionary<string, object?>>();
            for (var row = 1; row <= rows; row++)
            {
                batch.Add(FlowTestKit.Row(row));
            }

            return Task.FromResult<FlowBatch?>(new FlowBatch(batch));
        }
    }

    private sealed class Dropped(string name) : IFlowOutput
    {
        public string Name { get; } = name;

        public Task Write(FlowBatch batch, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
