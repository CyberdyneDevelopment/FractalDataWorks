using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base endpoint for setting the data classification of one or more fields of a data set (FDW-938, FDW-960).
/// </summary>
/// <remarks>
/// A data set's fields can be written only by replacing all of them. This names the fields by durable
/// id, sets every one to the level and saves the data set once, so classifying a selection writes one
/// version of the data set. One field is a selection of one.
/// <para>
/// All or nothing: an id the data set does not have refuses the request and nothing is changed.
/// </para>
/// </remarks>
public abstract class ClassifyDataSetFieldsEndpointBase
    : CrudUpdateEndpointBase<ClassifyDataSetFieldsRequest, List<ClassifiedItemResponse>>
{
    private readonly IDataSetConfigurationProvider _dataSetProvider;

    /// <summary>Initializes a new instance of the <see cref="ClassifyDataSetFieldsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSetProvider">Reads and saves the data set.</param>
    protected ClassifyDataSetFieldsEndpointBase(
        ILogger<ClassifyDataSetFieldsEndpointBase> logger, IDataSetConfigurationProvider dataSetProvider) : base(logger)
    {
        _dataSetProvider = dataSetProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datasets";

    /// <inheritdoc />
    protected override string Route => $"/{ResourceName}/{{Name}}/fields/classification";

    /// <summary>Returns the data set as the resource identifier.</summary>
    protected override string GetResourceIdentifier(ClassifyDataSetFieldsRequest request) => request.Name;

    /// <summary>Finds the named fields; a data set that does not exist answers 404, a field it lacks refuses the request.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<ClassifiedItemResponse>?>> FindForUpdate(
        ClassifyDataSetFieldsRequest request, CancellationToken ct)
    {
        var dataSet = await _dataSetProvider.Get(request.Name, ConfigurationLevels.Children, ct).ConfigureAwait(false);
        if (!dataSet.HasSucceeded(out var dataSetValue)) return dataSet.PassUp<List<ClassifiedItemResponse>?>();
        if (dataSetValue is null) return Result<List<ClassifiedItemResponse>?>.NoValue();

        var fields = Find(dataSetValue, DataSetFieldAccess.Of(dataSetValue), request);
        return !fields.HasSucceeded(out var fieldsValue)
            ? fields.PassUp<List<ClassifiedItemResponse>?>()
            : Result<List<ClassifiedItemResponse>?>.Succeeded(fieldsValue!.Select(Describe).ToList());
    }

    /// <summary>Refuses a classification that names no level.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result> ValidateUpdate(
        ClassifyDataSetFieldsRequest request, List<ClassifiedItemResponse> existing, CancellationToken ct)
        => Task.FromResult(DataClassificationValidator.Validate(request.ClassificationId, Logger));

    /// <summary>Sets every named field's classification and saves the data set once.</summary>
    /// <remarks>
    /// The fields are changed on the composed data set before the save, and the composed rows may be the
    /// gateway's cached ones. A save that fails puts every old value back.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<ClassifiedItemResponse>>> Update(
        ClassifyDataSetFieldsRequest request, List<ClassifiedItemResponse> existing, CancellationToken ct)
    {
        var dataSet = await _dataSetProvider.Get(request.Name, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (!dataSet.HasSucceeded(out var dataSetValue)) return dataSet.PassUp<List<ClassifiedItemResponse>>();
        if (dataSetValue is not { } current)
            return Failure.From(DataSetEndpointLog<CrudUpdateEndpointBase<ClassifyDataSetFieldsRequest, List<ClassifiedItemResponse>>>.DataSetNotFound(Logger, request.Name));

        var all = DataSetFieldAccess.Of(current);
        var fields = Find(current, all, request);
        if (!fields.HasSucceeded(out var fieldsValue)) return fields.PassUp<List<ClassifiedItemResponse>>();

        var previous = fieldsValue!.Select(field => (field, field.ClassificationId)).ToList();
        foreach (var field in fieldsValue!)
            field.ClassificationId = request.ClassificationId;

        // Why the fields are put back before the save: a kind that keeps its fields apart gave a copy, and a change to the copy is not a change to the data set (FDW-5505).
        DataSetFieldAccess.Keep(current, all);
        var saved = await _dataSetProvider.Update(current, "DataSet", current.Implementation, current.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            foreach (var (field, classificationId) in previous)
                field.ClassificationId = classificationId;
            return saved.PassUp<List<ClassifiedItemResponse>>();
        }

        return Result<List<ClassifiedItemResponse>>.Succeeded(fieldsValue!.Select(Describe).ToList());
    }

    // Every field the request names, or the failure naming the ones the data set does not have. A
    // repeated id is one field.
    [ReturnsResultCodes(20000, 31008)]
    private Result<IReadOnlyList<DataSetFieldConfiguration>> Find(IDataSetImplementationConfiguration dataSet, IList<DataSetFieldConfiguration> all, ClassifyDataSetFieldsRequest request)
    {
        var wanted = request.FieldIds.Distinct().ToList();
        if (wanted.Count == 0)
            return Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<ClassifyDataSetFieldsRequest, List<ClassifiedItemResponse>>>.BulkTargetsMissing(Logger, "classify", "field", dataSet.Name));

        var byId = all.ToDictionary(field => field.Id);
        var missing = wanted.Where(id => !byId.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            return Failure.From(DataStoreEndpointLog<CrudUpdateEndpointBase<ClassifyDataSetFieldsRequest, List<ClassifiedItemResponse>>>.BulkTargetsNotFound(Logger, "classify", dataSet.Name, "field", string.Join(", ", missing)));

        return Result<IReadOnlyList<DataSetFieldConfiguration>>.Succeeded(wanted.Select(id => byId[id]).ToList());
    }

    private static ClassifiedItemResponse Describe(DataSetFieldConfiguration field) => new()
    {
        Id = field.Id,
        Kind = "Field",
        Name = field.Name,
        ClassificationId = field.ClassificationId
    };
}
