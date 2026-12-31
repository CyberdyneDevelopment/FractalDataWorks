using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests;

/// <summary>Keeps a value for the later steps of the scenario, whose filters refer to it as <c>{{parameter}}</c>.</summary>
[TypeOption(typeof(DataTestStepExecutors), "Parameter")]
public sealed class ParameterStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="ParameterStepExecutor"/> class.</summary>
    public ParameterStepExecutor()
        : base("Parameter", typeof(DataTestParameterStep)) { }

    /// <inheritdoc />
    [ReturnsResultCodeRange(22015, 22016)]
    public override Task<Result> Execute(IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestParameterStep)step;
        return Task.FromResult(context.Give(typed.Parameter, typed.Value));
    }
}
