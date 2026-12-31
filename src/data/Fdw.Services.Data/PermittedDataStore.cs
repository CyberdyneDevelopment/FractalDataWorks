using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>
/// The one way a write finds the data store it changes (FDW-5598): the store is handed out only once the caller's tenant has been asked whether it may change it
/// (<see cref="IDataStoreConfigurationProvider.PermitWrite"/>), so nothing a write says afterwards can tell a caller about a store it may not change.
/// </summary>
/// <remarks>
/// A write of a store that exists reads it here, before it looks at a path, a container, a field, the store's type, its connection or an owner. A failed read is
/// passed up with its own code, a store that is not there to this reader answers a successful null, and a refused caller is answered the refusal alone. A read that
/// changes nothing does not ask: a store the caller cannot see is already not there to it.
/// </remarks>
public static class PermittedDataStore
{
    /// <summary>Finds a whole data store by name for a write.</summary>
    /// <param name="stores">The data store provider.</param>
    /// <param name="name">The data store's name.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The store the caller may change; a successful null when there is no such store; the read's own failure; or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IDataStoreImplementationConfiguration?>> Find(
        IDataStoreConfigurationProvider stores, string name, CancellationToken cancellationToken = default) =>
        await Permit(stores, await stores.Get(name, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    /// <summary>Finds a data store by name for a write, read to the depth and with the members the caller states.</summary>
    /// <param name="stores">The data store provider.</param>
    /// <param name="name">The data store's name.</param>
    /// <param name="levels">How many levels of the store to read.</param>
    /// <param name="options">Which members the read fills.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The store the caller may change; a successful null when there is no such store; the read's own failure; or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IDataStoreImplementationConfiguration?>> Find(
        IDataStoreConfigurationProvider stores, string name, int levels, ConfigurationReadOptions options, CancellationToken cancellationToken = default) =>
        await Permit(stores, await stores.Get(name, levels, options, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(read))]
    private static async Task<Result<IDataStoreImplementationConfiguration?>> Permit(
        IDataStoreConfigurationProvider stores, Result<IDataStoreImplementationConfiguration> read, CancellationToken cancellationToken)
    {
        if (!read.HasSucceeded(out var readValue)) return read.PassUp<IDataStoreImplementationConfiguration?>();
        if (readValue is not { } store) return Result<IDataStoreImplementationConfiguration?>.NoValue();

        var permitted = await stores.PermitWrite(store.Id, cancellationToken).ConfigureAwait(false);
        return !permitted.IsSuccess
            ? permitted.PassUp<IDataStoreImplementationConfiguration?>()
            : Result<IDataStoreImplementationConfiguration?>.Succeeded(store);
    }
}
