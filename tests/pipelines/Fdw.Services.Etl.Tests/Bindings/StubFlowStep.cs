using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A step of FlowRunReporting.feature that runs what it is given.</summary>
internal sealed class StubFlowStep(string name, Func<FlowStepContext, CancellationToken, Task<IGenericResult>> run) : IFlowStep
{
    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public Task<IGenericResult> Run(FlowStepContext context, CancellationToken cancellationToken = default) => run(context, cancellationToken);
}
