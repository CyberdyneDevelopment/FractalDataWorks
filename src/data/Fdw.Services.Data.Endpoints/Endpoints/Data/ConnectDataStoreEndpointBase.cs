using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.DataStores;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// <c>PATCH /datastores/{Name}/connect</c>: gives an abstract data store a connection, so it becomes real in place (FDW-8723).
/// </summary>
/// <remarks>
/// The store keeps its Id, its paths, containers and fields. Its store type becomes one its connection offers, and its save judges every container
/// against that type (<c>DataContainerTypeRule</c>, the rule every store write meets), so a container the type cannot hold refuses the whole change.
/// Only an abstract store is connected: one that already has a connection is refused (<c>DataStoreAlreadyConnected</c>, 409) and changes its connection
/// through its update.
/// </remarks>
public abstract class ConnectDataStoreEndpointBase : CrudUpdateEndpointBase<ConnectDataStoreRequest, DataStoreDetailResponse>
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly IConnectionConfigurationProvider _connectionProvider;

    /// <summary>Initializes a new instance of the <see cref="ConnectDataStoreEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreProvider">Reads the store.</param>
    /// <param name="connectionProvider">Resolves the connection by name.</param>
    protected ConnectDataStoreEndpointBase(
        ILogger<ConnectDataStoreEndpointBase> logger, IDataStoreConfigurationProvider dataStoreProvider, IConnectionConfigurationProvider connectionProvider) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
        _connectionProvider = connectionProvider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "datastores";

    /// <inheritdoc />
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/datastores/{Name}/connect";

    /// <inheritdoc />
    protected override string EndpointSummary => "Give an abstract data store a connection";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Makes an abstract data store real in place: it keeps its id, paths, containers and fields, is reached through the connection, and becomes a store type that connection offers. A container that type cannot hold refuses the change.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(ConnectDataStoreRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataStoreDetailResponse?>> FindForUpdate(ConnectDataStoreRequest request, CancellationToken ct)
    {
        var found = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        if (found.IsFailure || found.IsCancelled) return found.PassUp<DataStoreDetailResponse?>();

        return found.HasSucceeded(out var store) && store is { } present
            ? Result<DataStoreDetailResponse?>.Succeeded(DataStoreDetailMapping.Of(present, DataStoreDetailMapping.Path))
            : Result<DataStoreDetailResponse?>.NoValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataStoreDetailResponse>> Update(ConnectDataStoreRequest request, DataStoreDetailResponse existing, CancellationToken ct)
    {
        var found = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        if (found.IsFailure || found.IsCancelled) return found.PassUp<DataStoreDetailResponse>();
        if (!found.HasSucceeded(out var storeValue) || storeValue is not { } store)
            return Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<ConnectDataStoreRequest, DataStoreDetailResponse>>.DataStoreNotFound(Logger, request.Name));

        var stated = DataStoreConnection.Stated(store.Name, store.ConnectionId, store.Implementation, Logger);
        if (stated.IsFailure || stated.IsCancelled) return stated.PassUp<DataStoreDetailResponse>();
        if (stated.HasSucceeded(out var statedId) && statedId is not null)
        {
            return Failure.From(
                DataServiceResultCodes.ByName("DataStoreAlreadyConnected"), Logger, ResultDetails.Create("dataStore", store.Name));
        }

        var connection = await _connectionProvider.Get(request.ConnectionName, ct).ConfigureAwait(false);
        if (connection.IsFailure || connection.IsCancelled) return connection.PassUp<DataStoreDetailResponse>();
        if (!connection.HasSucceeded(out var connectionValue) || connectionValue is not { } reached)
            return Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<ConnectDataStoreRequest, DataStoreDetailResponse>>.ConnectionNotFound(Logger, request.ConnectionName, request.Name));

        var storeType = DataStoreTypeSelection.Select(store.Name, request.StoreType, reached.Implementation, Logger);
        if (!storeType.HasSucceeded(out var storeTypeValue)) return storeType.PassUp<DataStoreDetailResponse>();

        store.ConnectionId = reached.Id;
        store.Implementation = storeTypeValue!;
        var saved = await Resolve<IDataStoreWrites>().UpdateStore(store, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<DataStoreDetailResponse>();

        DataStoreEndpointLog<CrudUpdateEndpointBase<ConnectDataStoreRequest, DataStoreDetailResponse>>.DataStoreConnected(Logger, store.Name, reached.Name, store.Implementation);
        var detail = DataStoreDetailMapping.Of(store, DataStoreDetailMapping.Path);
        detail.ConnectionName = reached.Name;
        return Result<DataStoreDetailResponse>.Succeeded(detail);
    }
}
