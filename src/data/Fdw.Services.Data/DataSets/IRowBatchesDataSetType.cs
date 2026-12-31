using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Execution;

namespace Fdw.Services.Data;

/// <summary>A data set kind whose rows a caller can be given from one open query, in the order the caller asked for.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IRowBatchesDataSetType
{
    /// <summary>Opens the data set's rows, passing over the rows the command's page does when the source is a database.</summary>
    /// <param name="context">The data set, resolved and admitted, and what reaching its source needs.</param>
    /// <param name="command">The read, in an order that identifies each row; its paging says how many rows are passed over.</param>
    /// <param name="batchSize">How many rows are shaped together; at least one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows the caller disposes; None when this data set cannot be streamed; or why it failed.</returns>
    Task<Result<BatchShapedRecordSource?>> OpenBatches(
        DataSetExecutionContext context, IQueryCommand command, int batchSize, CancellationToken cancellationToken);
}
