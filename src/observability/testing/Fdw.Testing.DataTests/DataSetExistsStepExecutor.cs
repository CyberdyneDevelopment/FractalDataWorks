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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Execute(
        IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestDataSetStep)step;
        var found = await context.DataSets.Get(typed.DataSet, cancellationToken).ConfigureAwait(false);
        if (found.HasSucceeded(out var foundValue) && foundValue is not null)
            return Result.Succeeded();

        // A data set that is not there is a None: the step fails on it, and any other answer is passed up as it is.
        return found.IsNone
            ? Failure.From(DataTestRunLog<DataTestRunContext>.DataSetNotFound(context.Logger, typed.DataSet))
            : found.WithoutValue();
    }
}
