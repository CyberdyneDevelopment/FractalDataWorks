using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>Every row of the container holds a value in the field. An empty text is a value; null is not.</summary>
[TypeOption(typeof(DataTestStepExecutors), "NoEmptyField")]
public sealed class NoEmptyFieldStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="NoEmptyFieldStepExecutor"/> class.</summary>
    public NoEmptyFieldStepExecutor()
        : base("NoEmptyField", typeof(DataTestNoEmptyFieldStep)) { }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result> Execute(IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestNoEmptyFieldStep)step;
        return DataTestContainerRows.Read(
            context, typed.Address, [typed.Field], filter: null,
            values => values[0] is null
                ? Failure.From(DataTestRunLog<DataTestRunContext>.FieldEmpty(context.Logger, typed.Address.ToString(), typed.Field))
                : Result.Succeeded(),
            cancellationToken);
    }
}
