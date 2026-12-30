using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>
/// The writes of a data store that exists, each decided item by item: a path or container a workspace owns at its owner's scope (or by the platform
/// administrator's recorded override, FDW-7990), the rest by the store's rule (FDW-6968).
/// </summary>
/// <remarks>
/// The one way to change or delete a data store that exists. <see cref="IDataStoreConfigurationProvider"/> no longer offers its unchecked
/// <c>UpdateStore</c> and <c>DeleteStore</c>, so a new write path cannot skip the decision: it has nothing else to call.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataStoreWrites
{
    /// <summary>Saves a new version of a data store once every path and container it changes may be written by the caller.</summary>
    /// <param name="store">The store as it should be saved, carrying its durable Id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success; the first refusal, naming the owner or the store's permission; a failure when the store cannot be read, compared or written, or
    /// a use of the owner override cannot be recorded.</returns>
    Task<Result> UpdateStore(IDataStoreImplementationConfiguration store, CancellationToken cancellationToken = default);

    /// <summary>Deletes a data store once the caller may write every path and container it holds.</summary>
    /// <param name="storeId">The store's durable Id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success; the first refusal, naming the owner or the store's permission; a failure when the store cannot be read or deleted, or a use
    /// of the owner override cannot be recorded.</returns>
    Task<Result> DeleteStore(Guid storeId, CancellationToken cancellationToken = default);
}
