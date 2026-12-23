using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>Given the data set: the data set is one the caller can read the configuration of.</summary>
[TypeOption(typeof(DataTestStepExecutors), "DataSetExists")]
public sealed class DataSetExistsStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetExistsStepExecutor"/> class.</summary>
    public DataSetExistsStepExecutor()
        : base("DataSetExists", typeof(DataTestDataSetStep)) { }

    /// <inheritdoc />
    public override async Task<IGenericResult> Execute(
        IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestDataSetStep)step;
        var found = await context.DataSets.Get(typed.DataSet, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure) return found;

        return found.Value is null
            ? GenericResult.Failure(DataTestRunLog.DataSetNotFound(context.Logger, typed.DataSet))
            : GenericResult.Success();
    }
}
