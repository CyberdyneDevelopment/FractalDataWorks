using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests;

/// <summary>Keeps the rows a step supplies for the later steps of the scenario, which read them by the scratch container's name.</summary>
[TypeOption(typeof(DataTestStepExecutors), "ScratchContainer")]
public sealed class ScratchContainerStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="ScratchContainerStepExecutor"/> class.</summary>
    public ScratchContainerStepExecutor()
        : base("ScratchContainer", typeof(DataTestScratchContainerStep)) { }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result> Execute(IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestScratchContainerStep)step;
        return context.GiveRows(typed.Container, typed.Rows, cancellationToken);
    }
}
