using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A component that passes on every row of its input but the last ones, which it writes to its error output.</summary>
internal sealed class RejectingComponent(int rejected) : IFlowComponent, IFlowErrorOutputs
{
    public string Name => "check";

    public IReadOnlyList<string> Inputs { get; } = ["input"];

    public IReadOnlyList<string> Outputs { get; } = ["output", "error"];

    public IReadOnlyList<string> ErrorOutputs { get; } = ["error"];

    public async Task<IGenericResult> Run(IFlowPorts ports, CancellationToken cancellationToken = default)
    {
        var input = ports.Input("input");
        while (await input.Read(cancellationToken) is { } batch)
        {
            await ports.Output("output").Write(new FlowBatch([.. batch.Rows.SkipLast(rejected)]), cancellationToken);
            await ports.Output("error").Write(new FlowBatch([.. batch.Rows.TakeLast(rejected)]), cancellationToken);
        }

        return GenericResult.Success();
    }
}
