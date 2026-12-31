using System;
using System.Collections.Generic;
using System.Threading;
using Fdw.Results;

namespace Fdw.Services.Data;

/// <summary>A data set's rows as one open read hands them over: a batch at a time, each row as a page of the data set would carry it.</summary>
/// <remarks>A row holds the fields the read returned and no other, so a field the source does not return is absent, not null. The caller disposes it.</remarks>
public interface IDataSetRowBatches : IAsyncDisposable
{
    /// <summary>
    /// Gets a value indicating whether the rows the command passes over were passed over by the store itself, a database. Such a read may be closed at any row
    /// and opened again from there; and it should not stay open for long, because it may hold locks until its last row is taken.
    /// </summary>
    /// <value><see langword="false"/> when the rows come from their first one, whatever the command passes over.</value>
    bool Continues { get; }

    /// <summary>Reads the batches in order; a failure is the last element.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The batches.</returns>
    IAsyncEnumerable<Result<IReadOnlyList<Dictionary<string, object?>>>> Batches(CancellationToken cancellationToken = default);
}
