using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for previewing data from a DataSet.
/// Loads the DataSet configuration via IDataSetConfigurationProvider for its columns, then reads sample
/// rows from the data set itself.
/// </summary>
/// <remarks>
/// The rows are read through <see cref="DataSetQuery"/>, the one path every route that returns a data set's rows
/// takes (FDW-1075): the data set's read gate, the strategy's renames, transformations and calculated fields, and
/// each row cut down to the data set's declared fields. A preview shows exactly what a consumer of the data set
/// receives, never a column of the table under it that the data set does not declare.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class PreviewDataSetEndpointBase : CrudGetEndpointBase<PreviewDataSetRequest, PreviewDataSetResponse>
{
    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly DataSetQuery _query;

    /// <summary>Gets the logger.</summary>
    protected new ILogger<PreviewDataSetEndpointBase> Logger { get; }

    /// <summary>Initializes a new instance of the <see cref="PreviewDataSetEndpointBase"/> class.</summary>
    protected PreviewDataSetEndpointBase(
        IDataSetConfigurationProvider dataSetProvider,
        IDataGatewayProvider dataGateways,
        ILogger<PreviewDataSetEndpointBase> logger)
        : base(logger)
    {
        _dataSetProvider = dataSetProvider;
        Logger = logger ?? NullLogger<PreviewDataSetEndpointBase>.Instance;
        _query = new DataSetQuery(dataGateways, Logger.ForOwner<DataSetQuery>());
    }

    /// <inheritdoc />
    protected override string ResourceName => "datasets";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(PreviewDataSetRequest request) => request.Name;

    /// <inheritdoc />
    protected override Task<Result<PreviewDataSetResponse?>> FindByIdentifier(
        PreviewDataSetRequest request,
        CancellationToken ct)
        => PreviewDataSet(request.Name, request.MaxRows, ct);

    /// <summary>
    /// Loads the DataSet configuration for its columns, then reads sample rows from the data set.
    /// Override for custom preview behavior.
    /// </summary>
    protected virtual async Task<Result<PreviewDataSetResponse?>> PreviewDataSet(
        string dataSetName,
        int maxRows,
        CancellationToken ct)
    {
        DataSetEndpointLog<PreviewDataSetEndpointBase>.LoadingDataSet(Logger, dataSetName, string.Empty);

        var dsResult = await _dataSetProvider.Get(dataSetName, ct).ConfigureAwait(false);
        if (!dsResult.HasSucceeded(out var ds)) return dsResult.PassUp<PreviewDataSetResponse?>();

        if (ds is null)
        {
            DataSetEndpointLog<PreviewDataSetEndpointBase>.DataSetNotFound(Logger, dataSetName);
            return Result<PreviewDataSetResponse?>.NoValue();
        }

        var config = ds;

        var columns = config.Fields
            .Where(f => f.IsCurrent && !f.IsDeleted)
            .OrderBy(f => f.Ordinal)
            .Select(f => new PreviewColumnDto
            {
                Name = f.Name,
                DataType = f.TypeName,
                IsNullable = !f.IsRequired
            })
            .ToList();

        DataSetEndpointLog<PreviewDataSetEndpointBase>.LoadingSources(Logger, dataSetName);
        var rowCap = await PaginationQuery.ResolveCalculatedRowCap(HttpContext, Logger, ct).ConfigureAwait(false);
        if (!rowCap.HasSucceeded(out var rowCapValue)) return rowCap.PassUp<PreviewDataSetResponse?>();

        var page = await _query.Run(
            config, new DataQueryRequest { DataSetName = dataSetName, Take = maxRows }, maxRows, rowCapValue, DataSetQuery.Unscoped, ct)
            .ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue))
        {
            DataSetEndpointLog<PreviewDataSetEndpointBase>.PreviewRowsFetchFailed(Logger, dataSetName);
            return page.PassUp<PreviewDataSetResponse?>();
        }

        var read = pageValue!;
        return Result<PreviewDataSetResponse?>.Succeeded(new PreviewDataSetResponse
        {
            DataSetName = dataSetName,
            Columns = columns,
            Rows = read.Rows,
            HasMoreRows = read.HasMoreRows
        });
    }
}
