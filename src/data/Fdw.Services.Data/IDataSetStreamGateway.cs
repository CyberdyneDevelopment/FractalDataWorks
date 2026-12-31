using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Data;

/// <summary>A data gateway that can answer a data set's rows from one query, handed over a batch at a time.</summary>
/// <remarks>
/// <see cref="IDataGateway.OpenRecordSource(IDataCommand, DataSetTarget, CancellationToken)"/> reads a data set whichever way is stable, and not every way
/// follows the order a command states. This one follows it, or answers that the data set cannot be streamed, and the caller reads pages instead.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataSetStreamGateway
{
    /// <summary>Opens a data set's rows as one query, in the order the command states.</summary>
    /// <param name="command">
    /// The read: a query over the data set's field names, in an order that identifies each row. Of its paging only the rows passed over are used, and only
    /// where <see cref="IDataSetRowBatches.Continues"/> says so.
    /// </param>
    /// <param name="target">The data set to read, resolved and admitted as for every other command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The batches the caller disposes; None when the data set's kind or its source's connection does not stream; or why
    /// the read failed.
    /// </returns>
    Task<Result<IDataSetRowBatches?>> OpenRowBatches(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default);
}
