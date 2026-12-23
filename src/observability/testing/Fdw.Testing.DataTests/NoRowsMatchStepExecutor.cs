using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>No row of the data set matches the filter. The filter is written in the text grammar of a load step's filter expression (<see cref="LoadFilterExpressions"/>).</summary>
[TypeOption(typeof(DataTestStepExecutors), "NoRowsMatch")]
public sealed class NoRowsMatchStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="NoRowsMatchStepExecutor"/> class.</summary>
    public NoRowsMatchStepExecutor()
        : base("NoRowsMatch", typeof(DataTestNoRowsMatchStep)) { }

    /// <inheritdoc />
    public override async Task<IGenericResult> Execute(
        IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestNoRowsMatchStep)step;
        var filter = await context.FilterRows(typed.DataSet, typed.Filter, cancellationToken).ConfigureAwait(false);
        if (filter.IsFailure) return filter;

        var opened = await context.OpenRows(typed.DataSet, filter.Value, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure) return opened;
        if (opened.Value is not { } source)
            return GenericResult.Failure(DataTestRunLog.NoRecordSource(context.Logger, typed.DataSet));

        await using (source.ConfigureAwait(false))
        {
            await foreach (var record in source.Read(cancellationToken).ConfigureAwait(false))
            {
                if (record.IsFailure) return record;
                return GenericResult.Failure(DataTestRunLog.RowsMatch(context.Logger, typed.DataSet, typed.Filter));
            }

            return GenericResult.Success();
        }
    }
}
