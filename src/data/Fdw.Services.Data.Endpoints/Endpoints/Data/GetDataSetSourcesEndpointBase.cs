using Fdw.Services.Data.Clients.Models;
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
/// Generic base endpoint for retrieving sources for a specific data set.
/// Uses IDataSetConfigurationProvider for the dataset lookup; sources are part of the composed aggregate.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class GetDataSetSourcesEndpointBase : CrudGetEndpointBase<DataSetNameRequest, List<DataSetSourcePayload>>
{
    private readonly IDataSetConfigurationProvider _dataSetProvider;

    /// <summary>Initializes a new instance of the <see cref="GetDataSetSourcesEndpointBase"/> class.</summary>
    protected GetDataSetSourcesEndpointBase(ILogger<GetDataSetSourcesEndpointBase> logger, IDataSetConfigurationProvider dataSetProvider) : base(logger)
    {
        _dataSetProvider = dataSetProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datasets";

    /// <summary>Returns the data set name as the resource identifier.</summary>
    protected override string GetResourceIdentifier(DataSetNameRequest request) => request.Name;

    /// <summary>Finds a data set by name and returns its sources.</summary>
    protected override Task<Result<List<DataSetSourcePayload>?>> FindByIdentifier(DataSetNameRequest request, CancellationToken ct)
    {
        return LoadDataSetSources(request.Name, ct);
    }

    /// <summary>
    /// Loads the data set's sources, each with its field mappings. Override for custom behavior.
    /// </summary>
    /// <remarks>
    /// Reads only the sources and what hangs from them; the data set's fields, joins and filters are
    /// not composed (FDW-951). A data set that does not exist fails as not found.
    /// </remarks>
    protected virtual async Task<Result<List<DataSetSourcePayload>?>> LoadDataSetSources(string dataSetName, CancellationToken ct)
    {
        DataSetEndpointLog<CrudGetEndpointBase<DataSetNameRequest, List<DataSetSourcePayload>>>.LoadingSources(Logger, dataSetName);

        var read = await _dataSetProvider.Get<DataSetSourceConfiguration>(dataSetName, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue)) return read.PassUp<List<DataSetSourcePayload>?>();

        var sources = readValue!.Select(DataSetQueryHelper.MapToSourceDto).ToList();
        return ((List<DataSetSourcePayload>?)sources) is { } found ? Result<List<DataSetSourcePayload>?>.Succeeded(found) : Result<List<DataSetSourcePayload>?>.NoValue();
    }
}
