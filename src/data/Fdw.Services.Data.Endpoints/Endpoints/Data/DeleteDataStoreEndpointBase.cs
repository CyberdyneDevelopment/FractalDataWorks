using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for deleting a data store configuration.
/// </summary>
/// <typeparam name="TConfig">The concrete data store configuration type.</typeparam>
public abstract class DeleteDataStoreEndpointBase<TConfig> : CrudDeleteEndpointBase<DataStoreNameRequest>
    where TConfig : IDataStoreImplementationConfiguration
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;

    /// <summary>Initializes a new instance of the <see cref="DeleteDataStoreEndpointBase{TConfig}"/> class.</summary>
    protected DeleteDataStoreEndpointBase(ILogger<DeleteDataStoreEndpointBase<TConfig>> logger, IDataStoreConfigurationProvider dataStoreProvider) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <summary>Returns the data store name from the delete request.</summary>
    protected override string GetResourceIdentifier(DataStoreNameRequest request) => request.Name;

    /// <summary>Checks if the data store exists.</summary>
    protected override async Task<IGenericResult<bool>> CheckExistsForDelete(DataStoreNameRequest request, CancellationToken ct)
    {
        var found = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        return found.IsFailure ? found.ToNewResult<bool>() : GenericResult<bool>.Success(found.Value is not null);
    }

    /// <summary>Deletes the data store configuration via the DataGateway.</summary>
    protected override async Task<IGenericResult> Delete(DataStoreNameRequest request, CancellationToken ct)
    {
        var found = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        if (found.IsFailure) return found;

        return found.Value is { } store
            ? await Resolve<IDataStoreWrites>().DeleteStore(store.Id, ct).ConfigureAwait(false)
            : GenericResult.Failure(EndpointLogger.ResourceNotFound(Logger, "DataStore", request.Name));
    }
}
