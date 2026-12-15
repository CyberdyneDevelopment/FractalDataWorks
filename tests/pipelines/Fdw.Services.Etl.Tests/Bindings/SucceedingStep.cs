using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A step of a run that does nothing and succeeds (FDW-9639).</summary>
/// <param name="name">The step's name.</param>
internal sealed class SucceedingStep(string name) : IFlowStep
{
    /// <inheritdoc />
    public string Name => name;

    /// <inheritdoc />
    public Task<IGenericResult> Run(FlowStepContext context, CancellationToken cancellationToken = default) => Task.FromResult<IGenericResult>(GenericResult.Success());
}
