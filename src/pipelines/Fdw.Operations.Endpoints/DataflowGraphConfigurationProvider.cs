using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data.Clients.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Etl;
using Fdw.Services.Pipelines;

namespace Fdw.Operations.Endpoints;

/// <summary>
/// Owns all ConfigurationDb gateway access for the dataflow graph endpoint.
/// Reads DataSet, DataStore, DataSetSource, and Pipeline header rows for graph construction.
/// The endpoint injects this provider — never IConfigurationGateway directly.
/// </summary>
public class DataflowGraphConfigurationProvider
{


    private static string DataStoreName => PipelineTypes.ConfigurationConnection;
    private const string DataPath = "data";
    private const string PipePath = "pipe";
    private const int AllVariations = int.MaxValue - 1;

    private readonly IConfigurationGatewayProvider _gatewayProvider;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly ICategoryConfigurationProvider _categories;
    private readonly IDataStoreConfigurationProvider _dataStores;
    private readonly ILogger<DataflowGraphConfigurationProvider> _logger;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IConfigurationGateway>> Gateway(CancellationToken cancellationToken)
        => Task.FromResult(_gatewayProvider.Get(DataStoreName));

    /// <summary>
    /// Initializes a new instance of <see cref="DataflowGraphConfigurationProvider"/>.
    /// </summary>
    public DataflowGraphConfigurationProvider(
        IConfigurationGatewayProvider gatewayProvider,
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations,
        ICategoryConfigurationProvider categories,
        IDataStoreConfigurationProvider dataStores,
        ILogger<DataflowGraphConfigurationProvider>? logger = null)
    {
        _dataStores = dataStores;
        _gatewayProvider = gatewayProvider;
        _dataSets = dataSets;
        _variations = variations;
        _categories = categories;
        _logger = logger ?? NullLogger<DataflowGraphConfigurationProvider>.Instance;
    }

    /// <summary>
    /// Returns all current DataSet summary rows for graph node construction.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual async Task<Result<IReadOnlyList<DataSetRecord>>> LoadDataSets(
        CancellationToken cancellationToken = default)
    {
        var command = new QueryCommand<DataSetRecord>();

        var gatewayResult = await Gateway(cancellationToken).ConfigureAwait(false);
        if (gatewayResult.IsCancelled)
            return gatewayResult.PassUp<IReadOnlyList<DataSetRecord>>();

        if (!gatewayResult.HasSucceeded(out var gatewayResultValue) || gatewayResultValue is not { } gateway)
            return gatewayResult.Caused(DataflowGraphConfigurationProviderLog<DataflowGraphConfigurationProvider>.GatewayUnavailable(_logger, DataStoreName)).PassUp<IReadOnlyList<DataSetRecord>>();

        var result = await gateway.Execute<IEnumerable<DataSetRecord>>(
                command, new DataStoreTarget(DataStoreName, DataPath, "DataSet"), cancellationToken)
            .ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<IReadOnlyList<DataSetRecord>>();

        return Result<IReadOnlyList<DataSetRecord>>.Succeeded(resultValue?.ToList() ?? []);
    }

    /// <summary>
    /// Returns every data store, read through the data store domain, for graph node construction.
    /// </summary>
    /// <remarks>
    /// A store's description is not a column of <c>data.DataStore</c> (FDW-6208): the data store provider fills it from the descriptions table, so the graph
    /// takes each store from that provider and never queries the table itself. The store's own record is all a node draws, so nothing below it is read.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<IReadOnlyList<IDataStoreImplementationConfiguration>>> LoadDataStores(
        CancellationToken cancellationToken = default)
        => _dataStores.Get(ConfigurationLevels.RecordOnly, cancellationToken);

    /// <summary>
    /// Returns every configured data set with its sources, for graph edge construction.
    /// </summary>
    /// <remarks>
    /// A source row does not name its data set: it hangs from the data set by RowId. The data set
    /// domain composes each data set with its sources, so the edge comes from that aggregate.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<IReadOnlyList<IDataSetImplementationConfiguration>>> LoadDataSetSources(
        CancellationToken cancellationToken = default)
        => _dataSets.Get(cancellationToken);

    /// <summary>
    /// Returns the DataSet category tree, read once, so each data set node can name the path of the category it sits under.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<CategoryTree>> LoadDataSetCategories(CancellationToken cancellationToken = default)
        => CategoryTrees.Load(_categories, DataSetCategoryConfiguration.ImplementationName, _logger, cancellationToken);

    /// <summary>
    /// Returns every data set variation, read as domain rows in one query. A variation is not a data
    /// set: it is its own domain and holds no sources, so the rows alone carry what the graph draws.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual async Task<Result<IReadOnlyList<DataSetVariationDomainConfiguration>>> LoadVariations(
        CancellationToken cancellationToken = default)
    {
        var page = await _variations.Get(new DomainQuery(null, null, 0, AllVariations, false, null), cancellationToken)
            .ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue))
            return page.PassUp<IReadOnlyList<DataSetVariationDomainConfiguration>>();

        var rows = new List<DataSetVariationDomainConfiguration>();
        await foreach (var row in pageValue!.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
            rows.Add(row);

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<IReadOnlyList<DataSetVariationDomainConfiguration>>()
            : Result<IReadOnlyList<DataSetVariationDomainConfiguration>>.Succeeded(rows);
    }

    /// <summary>
    /// Returns whether a pipeline with the given name exists (case-insensitive).
    /// Used to validate the optional ?pipelineName filter before graph construction.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual async Task<Result<bool>> PipelineExists(
        string name, CancellationToken cancellationToken = default)
    {
        try
        {
            var command = new QueryCommand<System.Collections.Generic.Dictionary<string, object?>>();

            var gatewayResult = await Gateway(cancellationToken).ConfigureAwait(false);
            if (gatewayResult.IsCancelled)
                return gatewayResult.PassUp<bool>();

            if (!gatewayResult.HasSucceeded(out var gatewayResultValue) || gatewayResultValue is not { } gateway)
                return gatewayResult.Caused(DataflowGraphConfigurationProviderLog<DataflowGraphConfigurationProvider>.GatewayUnavailable(_logger, DataStoreName)).PassUp<bool>();

            var result = await gateway
                .Execute<IEnumerable<System.Collections.Generic.Dictionary<string, object?>>>(
                    command, new DataStoreTarget(DataStoreName, PipePath, "Pipeline"), cancellationToken)
                .ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue) || resultValue is null)
                return result.PassUp<bool>();

            var exists = resultValue.Any(p =>
                p.TryGetValue("Name", out var n)
                && n is string s
                && string.Equals(s, name, System.StringComparison.OrdinalIgnoreCase));

            return Result<bool>.Succeeded(exists);
        }
        catch (Exception ex)
        {
            return Failure.From(DataflowGraphConfigurationProviderLog<DataflowGraphConfigurationProvider>.PipelineFilterCheckFailed(_logger, ex));
        }
    }
}
