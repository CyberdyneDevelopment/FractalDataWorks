using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>The stored data stores a part of the platform keeps its own rows in (FDW-10819).</summary>
/// <remarks>
/// Such a store holds rows of every tenant, so its connection is open to the platform's services only. Each part of the platform that keeps rows in a stored
/// data store registers one of these.
/// </remarks>
public interface IOperationalStores
{
    /// <summary>Gets the names of the data stores.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names, none when the part keeps no rows, or the failure of the read. Asked in the system context.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyList<string>>> Names(CancellationToken cancellationToken = default);
}
