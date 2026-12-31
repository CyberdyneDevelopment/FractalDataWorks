using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for deleting a data set configuration.
/// Delegates all reads and deletes to IDataSetConfigurationProvider.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class DeleteDataSetEndpointBase : CrudDeleteEndpointBase<DataSetNameRequest>
{
    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly IDataSetVariationConfigurationProvider _variations;

    /// <summary>Initializes a new instance of the <see cref="DeleteDataSetEndpointBase"/> class.</summary>
    protected DeleteDataSetEndpointBase(
        ILogger<DeleteDataSetEndpointBase> logger,
        IDataSetConfigurationProvider dataSetProvider,
        IDataSetVariationConfigurationProvider variations) : base(logger)
    {
        _dataSetProvider = dataSetProvider;
        _variations = variations;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datasets";

    /// <summary>Returns the data set name from the delete request.</summary>
    protected override string GetResourceIdentifier(DataSetNameRequest request) => request.Name;

    /// <summary>Checks if the data set exists.</summary>
    protected override Task<Result<bool>> CheckExistsForDelete(DataSetNameRequest request, CancellationToken ct)
    {
        return CheckDataSetExists(request.Name, ct);
    }

    /// <summary>Deletes the data set configuration.</summary>
    protected override Task<Result> Delete(DataSetNameRequest request, CancellationToken ct)
    {
        return DeleteDataSet(request.Name, ct);
    }

    /// <summary>
    /// Checks if a data set exists by querying the provider.
    /// Override for custom behavior.
    /// </summary>
    protected virtual async Task<Result<bool>> CheckDataSetExists(string name, CancellationToken ct)
    {
        var result = await _dataSetProvider.Get(name, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue)) return result.PassUp<bool>();

        return Result<bool>.Succeeded(resultValue is not null);
    }

    /// <summary>
    /// Deletes the data set via the provider.
    /// Override for custom behavior.
    /// </summary>
    protected virtual async Task<Result> DeleteDataSet(string name, CancellationToken ct)
    {
        DataSetEndpointLog<CrudDeleteEndpointBase<DataSetNameRequest>>.DeletingDataSet(Logger, name);

        var loadResult = await _dataSetProvider.Get(name, ct).ConfigureAwait(false);
        if (!loadResult.HasSucceeded(out var load)) return loadResult.PassUp();

        if (load is null)
        {
            DataSetEndpointLog<CrudDeleteEndpointBase<DataSetNameRequest>>.DataSetNotFound(Logger, name);
            return Result.Succeeded();
        }

        var unvaried = await RefuseWhileVaried(load, ct).ConfigureAwait(false);
        if (!unvaried.IsSuccess) return unvaried;

        var deleteResult = await _dataSetProvider.Delete(load.Id, ct).ConfigureAwait(false);
        if (!deleteResult.IsSuccess)
        {
            DataSetEndpointLog<CrudDeleteEndpointBase<DataSetNameRequest>>.DataSetDeleteFailed(Logger, name, "Delete failed");
            return deleteResult;
        }

        DataSetEndpointLog<CrudDeleteEndpointBase<DataSetNameRequest>>.DataSetDeleted(Logger, name);
        return Result.Succeeded();
    }

    /// <summary>Refuses the delete while a workspace owns a variation of the data set: each one reads through to it.</summary>
    /// <remarks>
    /// One query on the variations' domain table, asking for a page of one with the count: the answer needed is
    /// whether any exist and how many to name. A delete retires the data set's rows and removes none, so no foreign
    /// key refuses it, and this is the only guard. The count is read as the caller; a variation row-level security
    /// hides from them does not block the delete.
    /// </remarks>
    private async Task<Result> RefuseWhileVaried(IDataSetImplementationConfiguration dataSet, CancellationToken ct)
    {
        var variations = await _variations.Get(
            new DomainQuery(
                new FilterExpression
                {
                    Root = new FilterCondition
                    {
                        PropertyName = nameof(DataSetVariationDomainConfiguration.BaseDataSetId),
                        Operator = FilterOperators.ByName("Equal"),
                        Value = dataSet.Id,
                    },
                },
                null, 0, 1, true, null),
            ct).ConfigureAwait(false);
        if (!variations.HasSucceeded(out var variationsValue)) return variations.PassUp();

        return variationsValue!.Total is > 0 and var count
            ? Failure.From(DataSetsResultCodes.ByName("DataSetHasVariations"), Logger, ResultDetails.Create("dataSet", dataSet.Name, "count", count.ToString(CultureInfo.InvariantCulture)))
            : Result.Succeeded();
    }
}
