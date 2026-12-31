using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations.Execution;

/// <summary>Writes execution items and rows of other tables in one transaction (FDW-10331).</summary>
public interface IExecutionItemTransactions
{
    /// <summary>Writes one item after the caller's own rows, in one transaction.</summary>
    /// <param name="write">The item's start, events and end.</param>
    /// <param name="ownRows">Writes the caller's rows on the open transaction. A failure rolls everything back.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The held item, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<HeldExecutionItem>> Write(
        ExecutionItemWrite write,
        Func<IDataGatewayTransaction, CancellationToken, Task<Result>> ownRows,
        CancellationToken cancellationToken = default);

    /// <summary>Writes several items after the caller's own rows, in one transaction (FDW-10398).</summary>
    /// <param name="writes">The items, a parent before its children.</param>
    /// <param name="ownRows">Writes the caller's rows on the open transaction. A failure rolls everything back.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The held items in the same order, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyList<HeldExecutionItem>>> Write(
        IReadOnlyList<ExecutionItemWrite> writes,
        Func<IDataGatewayTransaction, CancellationToken, Task<Result>> ownRows,
        CancellationToken cancellationToken = default);
}
