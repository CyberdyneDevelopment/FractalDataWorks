using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>
/// No two rows of the container hold the same values in the fields. The rows are read as a stream and compared here, so the check is the same for
/// every connection; the values read are kept in memory until it ends.
/// </summary>
[TypeOption(typeof(DataTestStepExecutors), "NoRepeatedValues")]
public sealed class NoRepeatedValuesStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="NoRepeatedValuesStepExecutor"/> class.</summary>
    public NoRepeatedValuesStepExecutor()
        : base("NoRepeatedValues", typeof(DataTestNoRepeatedValuesStep)) { }

    /// <inheritdoc />
    public override Task<IGenericResult> Execute(IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestNoRepeatedValuesStep)step;
        var seen = new HashSet<object?[]>(DataTestKeyComparer.Instance);
        return DataTestContainerRows.Read(
            context, typed.Address, typed.Fields, typed.Filter,
            values => seen.Add(values)
                ? GenericResult.Success()
                : GenericResult.Failure(DataTestRunLog.ValuesRepeated(
                    context.Logger, typed.Address.ToString(), string.Join(", ", typed.Fields), DataTestKeyComparer.Text(values))),
            cancellationToken);
    }
}
