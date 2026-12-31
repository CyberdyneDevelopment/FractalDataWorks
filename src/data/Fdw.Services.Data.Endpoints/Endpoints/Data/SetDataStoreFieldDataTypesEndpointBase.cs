using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base endpoint for setting the portable data type of one or more container fields of a data store (FDW-1103).
/// </summary>
/// <remarks>
/// A store's containers and fields cannot be written one at a time, so this names the fields by durable id,
/// gives every one the portable data type and saves the store once: typing a workbench selection writes one version
/// of the store. One field is a selection of one.
/// <para>
/// All or nothing: an id the store does not have refuses the request and nothing is changed.
/// </para>
/// </remarks>
public abstract class SetDataStoreFieldDataTypesEndpointBase
    : CrudUpdateEndpointBase<SetDataStoreFieldDataTypesRequest, List<DataTypedFieldResponse>>
{
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;

    /// <summary>Initializes a new instance of the <see cref="SetDataStoreFieldDataTypesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreProvider">Reads and saves the data store.</param>
    protected SetDataStoreFieldDataTypesEndpointBase(
        ILogger<SetDataStoreFieldDataTypesEndpointBase> logger, IDataStoreConfigurationProvider dataStoreProvider) : base(logger)
    {
        _dataStoreProvider = dataStoreProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores";

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="IDataStoreWrites"/> decides (FDW-6968): a path or container a workspace owns at its owner's scope (or by the platform
    /// administrator's recorded override), so a member of the owner who
    /// holds no store permission may change it; everything else by the store's rule, the <c>datastores:write</c> permission it asks as before.
    /// </remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => $"/{ResourceName}/{{Name}}/data-types";

    /// <summary>Returns the store as the resource identifier.</summary>
    protected override string GetResourceIdentifier(SetDataStoreFieldDataTypesRequest request) => request.Name;

    /// <summary>Finds the named fields; a store that does not exist answers 404, a field it lacks refuses the request.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<DataTypedFieldResponse>?>> FindForUpdate(
        SetDataStoreFieldDataTypesRequest request, CancellationToken ct)
    {
        var store = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue)) return store.PassUp<List<DataTypedFieldResponse>?>();
        if (storeValue is null) return Result<List<DataTypedFieldResponse>?>.NoValue();

        var fields = Find(storeValue, request);
        return !fields.HasSucceeded(out var fieldsValue)
            ? fields.PassUp<List<DataTypedFieldResponse>?>()
            : Result<List<DataTypedFieldResponse>?>.Succeeded(fieldsValue!.Select(Describe).ToList());
    }

    /// <summary>Refuses a data type the DataTypes collection does not declare.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result> ValidateUpdate(
        SetDataStoreFieldDataTypesRequest request, List<DataTypedFieldResponse> existing, CancellationToken ct)
        => Task.FromResult(DataTypeValidator.Validate(request.FrameworkDataType, Logger));

    /// <summary>Sets every named field's portable data type and saves the store once.</summary>
    /// <remarks>
    /// The fields are changed on the composed store before the save, and the composed rows may be the
    /// gateway's cached ones. A save that fails puts every old value back.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<DataTypedFieldResponse>>> Update(
        SetDataStoreFieldDataTypesRequest request, List<DataTypedFieldResponse> existing, CancellationToken ct)
    {
        var store = await PermittedDataStore.Find(_dataStoreProvider, request.Name, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue)) return store.PassUp<List<DataTypedFieldResponse>>();
        if (storeValue is not { } current)
            return Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<SetDataStoreFieldDataTypesRequest, List<DataTypedFieldResponse>>>.DataStoreNotFound(Logger, request.Name));

        var fields = Find(current, request);
        if (!fields.HasSucceeded(out var fieldsValue)) return fields.PassUp<List<DataTypedFieldResponse>>();

        var previous = fieldsValue!.Select(field => (field, field.FrameworkDataType)).ToList();
        foreach (var field in fieldsValue!)
            field.FrameworkDataType = request.FrameworkDataType;

        var saved = await Resolve<IDataStoreWrites>().UpdateStore(current, ct).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            foreach (var (field, frameworkDataType) in previous)
                field.FrameworkDataType = frameworkDataType;
            return saved.PassUp<List<DataTypedFieldResponse>>();
        }

        return Result<List<DataTypedFieldResponse>>.Succeeded(fieldsValue!.Select(Describe).ToList());
    }

    // Every field the request names, or the failure naming the ones the store does not have. Field ids are
    // unique across the store's containers; a repeated id is one field.
    [ReturnsResultCodes(20000, 31008)]
    private Result<IReadOnlyList<DataContainerFieldConfiguration>> Find(IDataStoreImplementationConfiguration store, SetDataStoreFieldDataTypesRequest request)
    {
        var wanted = request.FieldIds.Distinct().ToList();
        if (wanted.Count == 0)
            return Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<SetDataStoreFieldDataTypesRequest, List<DataTypedFieldResponse>>>.BulkTargetsMissing(Logger, "type", "field", store.Name));

        var byId = store.Paths
            .SelectMany(path => path.Containers)
            .SelectMany(container => container.Fields)
            .ToDictionary(field => field.Id);
        var missing = wanted.Where(id => !byId.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            return Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<SetDataStoreFieldDataTypesRequest, List<DataTypedFieldResponse>>>.BulkTargetsNotFound(Logger, "type", store.Name, "field", string.Join(", ", missing)));

        return Result<IReadOnlyList<DataContainerFieldConfiguration>>.Succeeded(wanted.Select(id => byId[id]).ToList());
    }

    private static DataTypedFieldResponse Describe(DataContainerFieldConfiguration field) => new()
    {
        Id = field.Id,
        Name = field.Name,
        FrameworkDataType = field.FrameworkDataType
    };
}
