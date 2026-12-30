using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>The data set holds exactly, at least or at most a number of rows. Its rows are read as a stream and counted; none is kept.</summary>
[TypeOption(typeof(DataTestStepExecutors), "RowCount")]
public sealed class RowCountStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="RowCountStepExecutor"/> class.</summary>
    public RowCountStepExecutor()
        : base("RowCount", typeof(DataTestRowCountStep)) { }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Execute(
        IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestRowCountStep)step;
        var opened = await context.OpenRows(typed.DataSet, filter: null, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue)) return opened.PassUp();
        if (openedValue is not { } source)
            return Failure.From(DataTestRunLog<DataTestRunContext>.NoRecordSource(context.Logger, typed.DataSet));

        await using (source.ConfigureAwait(false))
        {
            long rows = 0;
            await foreach (var record in source.Read(cancellationToken).ConfigureAwait(false))
            {
                if (!record.HasSucceeded(out _)) return record.PassUp();
                rows++;
            }

            return typed.Comparison.Holds(rows, typed.Count)
                ? Result.Succeeded()
                : Failure.From(DataTestRunLog<DataTestRunContext>.RowCountDiffers(context.Logger, typed.DataSet, rows, typed.Comparison.Words, typed.Count));
        }
    }
}
