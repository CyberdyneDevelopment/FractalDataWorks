using Fdw.Services.Data.Clients.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for retrieving fields for a specific data set.
/// Delegates reads to DataSetConfigurationProvider (which assembles field hierarchy on Get).
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class GetDataSetFieldsEndpointBase : CrudGetEndpointBase<DataSetNameRequest, List<DataSetFieldPayload>>
{
    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly IDataSetResolver _resolver;

    /// <summary>Initializes a new instance of the <see cref="GetDataSetFieldsEndpointBase"/> class.</summary>
    protected GetDataSetFieldsEndpointBase(ILogger<GetDataSetFieldsEndpointBase> logger, IDataSetConfigurationProvider dataSetProvider, IDataSetResolver resolver) : base(logger)
    {
        _dataSetProvider = dataSetProvider;
        _resolver = resolver;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datasets";

    /// <summary>
    /// Routes at <c>/datasets/{Name}/fields</c>. The default CRUD route is <c>/datasets/{Name}</c>,
    /// which collides with the GetDataSet endpoint and shadows this one. The fields sub-resource
    /// segment makes the route non-colliding and matches the calculation client's call.
    /// </summary>
    protected override string Route => $"/{ResourceName}/{{Name}}/fields";

    /// <summary>Returns the data set name as the resource identifier.</summary>
    protected override string GetResourceIdentifier(DataSetNameRequest request) => request.Name;

    /// <summary>Finds a data set by name and returns its fields.</summary>
    protected override Task<Result<List<DataSetFieldPayload>?>> FindByIdentifier(DataSetNameRequest request, CancellationToken ct)
    {
        return LoadDataSetFields(request.Name, ct);
    }

    /// <summary>
    /// Loads the data set's fields and returns them as field DTOs. Override for custom behavior.
    /// </summary>
    /// <remarks>
    /// Reads the data set as a record, for its Id, then its fields as records: its sources, joins and
    /// filters are not composed to answer a question about its fields (FDW-951).
    /// </remarks>
    protected virtual async Task<Result<List<DataSetFieldPayload>?>> LoadDataSetFields(string dataSetName, CancellationToken ct)
    {
        DataSetEndpointLog<CrudGetEndpointBase<DataSetNameRequest, List<DataSetFieldPayload>>>.LoadingFields(Logger, dataSetName);

        // A variation of a data set has the fields of the data set it varies (FDW-2390).
        var resolved = await _resolver.Resolve(dataSetName, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue)) return resolved.PassUp<List<DataSetFieldPayload>?>();

        if (resolvedValue is not { } named)
        {
            DataSetEndpointLog<CrudGetEndpointBase<DataSetNameRequest, List<DataSetFieldPayload>>>.DataSetNotFound(Logger, dataSetName);
            return Result<List<DataSetFieldPayload>?>.NoValue();
        }

        var read = await ReadFields(named.DataSet, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue)) return read.PassUp<List<DataSetFieldPayload>?>();

        var fields = readValue!
            .OrderBy(f => f.Ordinal)
            .Select(f => DataSetQueryHelper.MapToFieldDto(named.DataSet.Id, f))
            .ToList();

        return ((List<DataSetFieldPayload>?)fields) is { } found ? Result<List<DataSetFieldPayload>?>.Succeeded(found) : Result<List<DataSetFieldPayload>?>.NoValue();
    }

    // The shared field table's child-collection read for a kind that keeps its fields there, and the kind's own for one that keeps them apart: the data set read with
    // its children and asked for its fields (FDW-5505). The child read is by field type, which a kind with its own field table has no collection of.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataSetFieldConfiguration>>> ReadFields(IDataSetImplementationConfiguration dataSet, CancellationToken ct)
    {
        if (DataSetFieldAccess.Kept(dataSet.Implementation) is not { } keeping)
        {
            return await _dataSetProvider.Get<DataSetFieldConfiguration>(dataSet.Name, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        }

        var whole = await _dataSetProvider.Get(dataSet.Name, ConfigurationLevels.Children, ct).ConfigureAwait(false);
        if (!whole.HasSucceeded(out var wholeValue)) return whole.PassUp<IReadOnlyList<DataSetFieldConfiguration>>();
        return wholeValue is { } found
            ? Result<IReadOnlyList<DataSetFieldConfiguration>>.Succeeded(keeping.FieldsOf(found))
            : Failure.From(DataSetEndpointLog<CrudGetEndpointBase<DataSetNameRequest, List<DataSetFieldPayload>>>.DataSetNotFound(Logger, dataSet.Name));
    }

    /// <summary>
    /// Sends the fields whole, or one page of them when the caller asks with <c>?paged=true</c> (FDW-1194).
    /// </summary>
    /// <param name="found">The data set's fields, in ordinal order.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the send.</returns>
    /// <remarks>
    /// A page is cut in memory from the fields the read already returned, so it is the same read; what changes is how
    /// much the caller holds. <c>?q=</c> is compared with a field's name and its description, <c>?dataType=</c> keeps the
    /// fields of one data type (without regard to case), and <c>?total=true</c> adds how many fields were selected in all.
    /// Without <c>paged</c> the bare list is sent as it always was.
    /// </remarks>
    protected override async Task SendFound(List<DataSetFieldPayload> found, CancellationToken ct)
    {
        var dataType = HttpContext.Request.Query.TryGetValue("dataType", out var asked) && !string.IsNullOrWhiteSpace(asked.ToString())
            ? asked.ToString()
            : null;

        var answered = await SendPageWhenAsked(
            found,
            (field, search) => search.Selects(field.Name, field.Description)
                && (dataType is null || string.Equals(field.DataType, dataType, StringComparison.OrdinalIgnoreCase)),
            ct).ConfigureAwait(false);

        if (!answered)
            await base.SendFound(found, ct).ConfigureAwait(false);
    }
}
