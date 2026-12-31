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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Execute(
        IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestNoRowsMatchStep)step;
        var filter = await context.FilterRows(typed.DataSet, typed.Filter, cancellationToken).ConfigureAwait(false);
        if (!filter.HasSucceeded(out var filterValue)) return filter.PassUp();

        var opened = await context.OpenRows(typed.DataSet, filterValue, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue)) return opened.PassUp();
        if (openedValue is not { } source)
            return Failure.From(DataTestRunLog<DataTestRunContext>.NoRecordSource(context.Logger, typed.DataSet));

        await using (source.ConfigureAwait(false))
        {
            await foreach (var record in source.Read(cancellationToken).ConfigureAwait(false))
            {
                if (!record.HasSucceeded(out _)) return record.PassUp();
                return Failure.From(DataTestRunLog<DataTestRunContext>.RowsMatch(context.Logger, typed.DataSet, typed.Filter));
            }

            return Result.Succeeded();
        }
    }
}
