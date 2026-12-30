using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Looks one table up on a connection (FDW-7988): the one-table counterpart of <see cref="ISchemaDiscovery"/>, implemented by a connection type that can read
/// one table's fields from its store's catalog. A pipeline run uses it for a table that is not a recorded container of its data store.
/// </summary>
/// <remarks>
/// Callers never test a connection type by name; they read the connection's chosen discovery option against its kind's declared options first, exactly as a
/// whole-store discovery does, and a kind that does not implement this cannot look one table up, which is its own coded failure.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ISingleContainerDiscovery
{
    /// <summary>Reads one table or view of the store.</summary>
    /// <param name="connection">The connection to read through.</param>
    /// <param name="discoveryType">The connection's chosen option; always one of this kind's declared options, and always one that discovers.</param>
    /// <param name="pathValue">The path the table is in, as the store states it (a schema for a SQL store).</param>
    /// <param name="containerName">The table's name.</param>
    /// <param name="cancellationToken">Cancels the read; a cancel is passed up as a cancel.</param>
    /// <returns>
    /// The table as a container with its fields and keys; a success that holds nothing when the store has no such table that the connection's login can see;
    /// a failure when the read itself failed, which is never answered as "not there".
    /// </returns>
    Task<Result<IStorageContainer?>> DiscoverContainer(
        IGenericConnection connection,
        ISchemaDiscoveryType discoveryType,
        string pathValue,
        string containerName,
        CancellationToken cancellationToken);
}
