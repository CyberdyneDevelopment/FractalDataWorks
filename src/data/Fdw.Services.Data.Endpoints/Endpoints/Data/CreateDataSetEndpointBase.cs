using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions.Results;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.AspNetCore.Http;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Services.Configuration;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for creating a new data set configuration.
/// Delegates all reads and writes to IDataSetConfigurationProvider.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class CreateDataSetEndpointBase : CrudCreateEndpointBase<CreateDataSetRequest, DataSetDetailResponse>
{
    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly ICategoryConfigurationProvider _categories;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IDataStoreConfigurationProvider _dataStores;

    /// <summary>Initializes a new instance of the <see cref="CreateDataSetEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSetProvider">Finds and saves the data set.</param>
    /// <param name="categories">Resolves the category the request names.</param>
    /// <param name="authContext">Identifies the caller, who owns the new data set (FDW-4346).</param>
    /// <param name="dataStores">Reads the data stores the sources name, from which the data set's kind is worked out (FDW-6806).</param>
    protected CreateDataSetEndpointBase(
        ILogger<CreateDataSetEndpointBase> logger, IDataSetConfigurationProvider dataSetProvider, ICategoryConfigurationProvider categories,
        IAuthenticationContextAccessor authContext, IDataStoreConfigurationProvider dataStores) : base(logger)
    {
        _dataSetProvider = dataSetProvider;
        _categories = categories;
        _authContext = authContext;
        _dataStores = dataStores;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datasets";

    /// <summary>Returns the data set name from the create request.</summary>
    protected override string GetResourceName(CreateDataSetRequest request) => request.Name;

    /// <summary>Checks whether a data set with the requested name already exists.</summary>
    protected override Task<Result<bool>> CheckExists(CreateDataSetRequest request, CancellationToken ct)
    {
        return CheckDataSetExists(request.Name, ct);
    }

    /// <summary>Creates the data set configuration and persists it.</summary>
    protected override Task<Result<DataSetDetailResponse>> Create(CreateDataSetRequest request, CancellationToken ct)
    {
        return CreateDataSet(request, ct);
    }

    /// <summary>
    /// Checks if a data set already exists by querying the provider.
    /// Override for custom behavior.
    /// </summary>
    protected virtual async Task<Result<bool>> CheckDataSetExists(string name, CancellationToken ct)
    {
        var result = await _dataSetProvider.Get(name, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue)) return result.PassUp<bool>();

        var exists = resultValue is not null;
        if (exists) DataSetEndpointLog<CrudCreateEndpointBase<CreateDataSetRequest, DataSetDetailResponse>>.DataSetAlreadyExists(Logger, name);
        return Result<bool>.Succeeded(exists);
    }

    /// <summary>
    /// Creates and saves a new data set, returning as detail DTO.
    /// Override for custom behavior.
    /// </summary>
    protected virtual async Task<Result<DataSetDetailResponse>> CreateDataSet(CreateDataSetRequest request, CancellationToken ct)
    {
        DataSetEndpointLog<CrudCreateEndpointBase<CreateDataSetRequest, DataSetDetailResponse>>.CreatingDataSet(Logger, request.Name);

        // The kind is worked out from the sources, never stated (FDW-6806).
        var kind = await DataSetKindDerivation.Derive(
            request.Name, [.. request.Sources.Select(source => (source.SourceName, (string?)source.DataStoreName, source.SourceKind))], _dataStores, Logger, ct)
            .ConfigureAwait(false);
        if (!kind.HasSucceeded(out var kindValue)) return kind.PassUp<DataSetDetailResponse>();

        // An absolute address in a source's path, container name or endpoint would replace its connection's own address (FDW-9244).
        var addressed = await StatedAddressGate.AdmitSources(
            _dataStores, Resolve<IConnectionConfigurationProvider>, request.Sources, Resolve<IOutboundAddressPolicy>, Logger, ct).ConfigureAwait(false);
        if (!addressed.IsSuccess) return addressed.PassUp<DataSetDetailResponse>();

        var federationValidation = DataSetQueryHelper.ValidateFederationStrategy(
            kindValue!, request.FederationStrategy, request.Name, Logger);
        if (!federationValidation.HasSucceeded(out _)) return federationValidation.PassUp<DataSetDetailResponse>();

        var partsValidation = DataSetQueryHelper.ValidateKindParts(
            kindValue!, request.Joins.Count > 0, request.Aggregates.Count > 0, request.SourceCombination,
            request.FederationOptions.Count > 0, request.Name, Logger);
        if (!partsValidation.HasSucceeded(out _)) return partsValidation.PassUp<DataSetDetailResponse>();

        var aggregatesValidation = DataSetQueryHelper.ValidateAggregates(request.Aggregates, request.Name, Logger);
        if (!aggregatesValidation.HasSucceeded(out _)) return aggregatesValidation.PassUp<DataSetDetailResponse>();

        var mappingsValidation = DataSetQueryHelper.ValidateFieldMappings(request.Sources, request.Name, Logger);
        if (!mappingsValidation.HasSucceeded(out _)) return mappingsValidation.PassUp<DataSetDetailResponse>();

        // The data set's classification and each field's, before anything is written.
        var classified = DataClassificationValidator.Validate(request.Fields.Select(f => f.ClassificationId).OfType<int>().Prepend(request.ClassificationId), Logger);
        if (!classified.IsSuccess) return classified.PassUp<DataSetDetailResponse>();

        // Each field's datum type and data type.
        var typed = DataSetQueryHelper.ValidateFieldTypes(request.Fields, Logger);
        if (!typed.IsSuccess) return typed.PassUp<DataSetDetailResponse>();

        // The category the request names, before anything is written.
        var category = await DataSetCategoryLinks.Requested(_categories, request.Category, Logger, ct).ConfigureAwait(false);
        if (!category.HasSucceeded(out var categoryValue)) return category.PassUp<DataSetDetailResponse>();

        // The caller owns the data set they create; a caller that cannot be named is refused, never stored as no owner (FDW-4346).
        if (_authContext.Current is not { } caller)
        {
            return Failure.From(DataSetsResultCodes.ByName("OwnerUnresolved"), Logger, ResultDetails.Create("name", request.Name, "reason", "no authentication context"));
        }

        if (!Guid.TryParse(caller.UserId, out var ownerUserId))
        {
            return Failure.From(DataSetsResultCodes.ByName("OwnerUnresolved"), Logger, ResultDetails.Create("name", request.Name, "reason", "UserId is not a Guid"));
        }

        // An owner the request states is judged before anything is written; one it leaves out is the caller (FDW-8785).
        var owner = await DataSetOwnerRequests.OfCreate(request.Owner, request.Name, ownerUserId, HttpContext, ct).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ownerValue)) return owner.PassUp<DataSetDetailResponse>();

        // A value the caller chooses is refused when left out, never assumed (FDW-3931).
        var built = DataSetConfigurationFactory.Create(
            request, kindValue!, categoryValue.Id, ownerValue!, new DataSetRequestValues(request.Name, Logger), Logger);
        if (!built.HasSucceeded(out var builtValue)) return built.PassUp<DataSetDetailResponse>();

        var config = builtValue!;

        // A workspace the request states owns the data set instead of the default one, in the unit that makes it (FDW-9475).
        using var stated = StatedPlacement.State(request.OwningWorkspace, "DataSet");
        var saveResult = await _dataSetProvider.Create(config, "DataSet", config.Implementation, config.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            DataSetEndpointLog<CrudCreateEndpointBase<CreateDataSetRequest, DataSetDetailResponse>>.DataSetCreateFailed(Logger, request.Name, "Save failed");
            return saveResult.PassUp<DataSetDetailResponse>();
        }

        DataSetEndpointLog<CrudCreateEndpointBase<CreateDataSetRequest, DataSetDetailResponse>>.DataSetCreated(Logger, config.Name);
        return DataSetCategoryLinks.Describe(DataSetQueryHelper.MapToDetail(config), categoryValue.Tree, config.CategoryId, Logger);
    }

    /// <summary>Sends a 201 Created response with the data set detail.</summary>
    protected override Task SendCreatedResponse(DataSetDetailResponse detail, CancellationToken ct)
    {
        return Send.ResponseAsync(detail, 201, ct);
    }
}
