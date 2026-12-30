using System;
using Fdw.Services.Connections.Abstractions;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions.Results;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Validation;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Logging;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Services.Data.DataStores;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for updating an existing data store configuration.
/// </summary>
/// <typeparam name="TConfig">The concrete data store configuration type.</typeparam>
public abstract class UpdateDataStoreEndpointBase<TConfig> : CrudUpdateEndpointBase<UpdateDataStoreRequest, DataStoreDetailResponse>
    where TConfig : class, IDataStoreImplementationConfiguration
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly IConnectionConfigurationProvider _connectionProvider;

    /// <summary>Initializes a new instance of the <see cref="UpdateDataStoreEndpointBase{TConfig}"/> class.</summary>
    protected UpdateDataStoreEndpointBase(ILogger<UpdateDataStoreEndpointBase<TConfig>> logger, IDataStoreConfigurationProvider dataStoreProvider,
        IConnectionConfigurationProvider connectionProvider) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
        _connectionProvider = connectionProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <summary>Returns the data store name from the update request.</summary>
    protected override string GetResourceIdentifier(UpdateDataStoreRequest request) => request.Name;

    /// <summary>Finds the existing data store configuration to update.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataStoreDetailResponse?>> FindForUpdate(UpdateDataStoreRequest request, CancellationToken ct)
    {
        var found = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<DataStoreDetailResponse?>();

        return foundValue is { } store ? Result<DataStoreDetailResponse?>.Succeeded(MapToDetail((TConfig)store, request)) : Result<DataStoreDetailResponse?>.NoValue();
    }

    /// <summary>Updates the data store configuration and persists it via the DataGateway.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataStoreDetailResponse>> Update(UpdateDataStoreRequest request, DataStoreDetailResponse existing, CancellationToken ct)
    {
        var classified = DataClassificationValidator.Validate(ClassificationsNamedBy(request), Logger);
        if (!classified.IsSuccess) return classified.PassUp<DataStoreDetailResponse>();

        var existingResult = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        if (!existingResult.HasSucceeded(out var existingResultValue)) return existingResult.PassUp<DataStoreDetailResponse>();

        if (existingResultValue is not TConfig existingConfig)
        {
            return Failure.From(EndpointLogger<CrudUpdateEndpointBase<UpdateDataStoreRequest, DataStoreDetailResponse>>.ResourceNotFound(Logger, "DataStore", request.Name));
        }

        Guid? resolvedConnectionId = null;
        if (!string.IsNullOrEmpty(request.ConnectionName))
        {
            var resolved = await ResolveConnectionId(request.ConnectionName, request.Name, ct).ConfigureAwait(false);
            if (!resolved.HasSucceeded(out var resolvedValue)) return resolved.PassUp<DataStoreDetailResponse>();
            resolvedConnectionId = resolvedValue;
        }

        var updated = UpdateConfiguration(existingConfig, request, resolvedConnectionId);

        // Left out means unchanged, as for the other fields this PATCH carries.
        if (request.ClassificationId is { } classificationId)
        {
            updated.ClassificationId = classificationId;
        }

        var shown = await StateShown(updated, request, ct).ConfigureAwait(false);
        if (!shown.IsSuccess) return shown.PassUp<DataStoreDetailResponse>();

        // The response names the connection the store is now on. A PATCH that leaves the connection alone
        // carries no name, so the request cannot say; the store can. Read before the save so a connection
        // that cannot be read refuses the request, rather than answering after the change is already stored.
        var connectionName = await NameConnection(updated, ct).ConfigureAwait(false);
        if (!connectionName.HasSucceeded(out var connectionNameValue))
        {
            return connectionName.PassUp<DataStoreDetailResponse>();
        }

        // An absolute address in a path the request states would replace the connection's own address (FDW-9244).
        var addressed = await StatedAddressGate.Admit(
            _connectionProvider, updated.ConnectionId, updated.Name, (request.Paths ?? []).Select(path => path.PhysicalPath), Resolve<IOutboundAddressPolicy>, Logger, ct).ConfigureAwait(false);
        if (addressed.IsFailure || addressed.IsCancelled)
        {
            return addressed.PassUp<DataStoreDetailResponse>();
        }

        ApplyPaths(updated, request);
        DataStoreWorkingPaths.Apply(updated, request.WorkingPaths);

        var saveResult = await Resolve<IDataStoreWrites>().UpdateStore(updated, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            return saveResult.PassUp<DataStoreDetailResponse>();
        }

        var detail = MapToDetail(updated, request);
        detail.WorkingPaths = DataStoreWorkingPaths.Of(updated);
        detail.ConnectionName = connectionNameValue;
        return await DataStoreVisibility.Answered(_dataStoreProvider, detail, updated.VisibilityGroupId, ct).ConfigureAwait(false);
    }

    // Whether lineage maps draw the store, and the organizations it is narrowed to, each left alone when the request leaves it out. The organizations are the store's tenant's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> StateShown(TConfig updated, UpdateDataStoreRequest request, CancellationToken ct)
    {
        if (request.ShowInLineage is { } showInLineage)
            updated.ShowInLineage = showInLineage;

        if (request.VisibleToOrganizations is not { } organizations) return Result.Succeeded();

        var owner = await _dataStoreProvider.TenantOf(updated.Id, ct).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ownerTenantId)) return owner.PassUp();

        var narrowed = await DataStoreVisibility.GroupFor(_dataStoreProvider, Resolve<IOrganizationConfigurationProvider>(), updated.Name, ownerTenantId, organizations, Logger, ct).ConfigureAwait(false);
        if (!narrowed.HasSucceeded(out var visibilityGroupId)) return narrowed.PassUp();

        updated.VisibilityGroupId = visibilityGroupId;
        return Result.Succeeded();
    }

    /// <summary>Reads the name of the connection the store references.</summary>
    /// <remarks>
    /// The store's ConnectionId is a foreign key to conn.Connection, so a connection that cannot be read is
    /// a fault to report, not an absence to describe as an empty name.
    /// An abstract store has no connection to name (FDW-8723), so its answer is a None. A connection stated on an abstract store by the update is
    /// refused by the data store validator at the save: an abstract store is given a connection by the connect route.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string>> NameConnection(TConfig store, CancellationToken ct)
    {
        var connectionId = DataStoreConnection.Stated(store.Name, store.ConnectionId, store.Implementation, Logger);
        if (!connectionId.HasSucceeded(out var stated)) return connectionId.PassUp<string>();
        if (stated is not { } id) return Result<string>.NoValue();

        var connection = await _connectionProvider.Get(id, ct).ConfigureAwait(false);
        if (!connection.HasSucceeded(out var connectionValue)) return connection.Caused(DataStoreEndpointLog<CrudUpdateEndpointBase<UpdateDataStoreRequest, DataStoreDetailResponse>>.ConnectionNameUnresolved(Logger, store.ConnectionId, store.Name)).WithoutValue().PassUp<string>();

        return connectionValue is { } found
            ? Result<string>.Succeeded(found.Name)
            : Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<UpdateDataStoreRequest, DataStoreDetailResponse>>.ConnectionNameUnresolved(Logger, id, store.Name));
    }

    /// <summary>Applies the update request to the existing configuration. Override for type-specific fields.</summary>
    protected abstract TConfig UpdateConfiguration(TConfig existing, UpdateDataStoreRequest request, Guid? resolvedConnectionId);

    // The store's classification and each path's, checked before anything is written.
    private static IEnumerable<int> ClassificationsNamedBy(UpdateDataStoreRequest request)
    {
        // Left out, the store's classification is unchanged, so there is nothing to check.
        if (request.ClassificationId is { } named)
            yield return named;
        if (request.Paths is null)
            yield break;

        foreach (var path in request.Paths)
            yield return path.ClassificationId;
    }

    /// <summary>Replaces the store's paths with the ones the request carries.</summary>
    /// <param name="target">The configuration about to be saved.</param>
    /// <param name="request">The update being applied.</param>
    /// <remarks>
    /// Null means the caller said nothing about paths and the store keeps the ones it has; an empty
    /// list means the caller said it has none. The provider's Save cascades the result either way,
    /// so a path removed from the list is removed from the store.
    /// </remarks>
    protected static void ApplyPaths(TConfig target, UpdateDataStoreRequest request)
    {
        if (request.Paths is null)
        {
            return;
        }

        var byName = (target.Paths ?? []).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

        target.Paths = request.Paths
            .Select(p => new DataPathConfiguration
            {
                Id = byName.TryGetValue(p.Name, out var existing) ? existing.Id : default,
                Name = p.Name,
                PathValue = p.PhysicalPath,
                Description = p.Description,
                ClassificationId = p.ClassificationId,
                Containers = byName.TryGetValue(p.Name, out var kept) ? kept.Containers : [],
            })
            .ToList();
    }

    /// <summary>Maps the saved configuration to a detail DTO. Override for type-specific fields.</summary>
    protected abstract DataStoreDetailResponse MapToDetail(TConfig savedConfig, UpdateDataStoreRequest request);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> ResolveConnectionId(string connectionName, string storeName, CancellationToken ct)
    {
        var connection = await _connectionProvider.Get(connectionName, ct).ConfigureAwait(false);
        if (!connection.HasSucceeded(out var connectionValue)) return connection.PassUp<Guid>();

        return connectionValue is { } found
            ? Result<Guid>.Succeeded(found.Id)
            : Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<UpdateDataStoreRequest, DataStoreDetailResponse>>.ConnectionNotFound(Logger, connectionName, storeName));
    }
}
