using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints;

/// <summary>Reads what the dataflow graph layers draw from.</summary>
internal static class DataflowGraphInputsLoader
{
    /// <summary>
    /// Reads the data sets, datastores, sources and pipelines. A failed read of any of them fails the
    /// load: the graph is rooted at the pipelines, so an unread pipeline list would draw an empty
    /// graph and call it the answer.
    /// </summary>
    /// <remarks>
    /// When <paramref name="nameCategories"/> is true the DataSet category tree is read and the data sets the pipelines reach are
    /// labelled with their category path; a layer that draws no categories (the sources layer) states false and does not pay for the read.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<DataflowGraphInputs>> Load(
        DataflowGraphConfigurationProvider provider,
        IPipelineConfigurationProvider pipelineProvider,
        ILogger<DataflowLayerEndpointBase> logger,
        bool nameCategories,
        CancellationToken cancellationToken = default)
    {
        DataflowGraphConfigurationProviderLog<DataflowLayerEndpointBase>.LoadTrace(logger);

        var dataSets = await provider.LoadDataSets(cancellationToken).ConfigureAwait(false);
        if (!dataSets.HasSucceeded(out var dataSetsValue))
            return dataSets.PassUp<DataflowGraphInputs>();

        var dataStores = await provider.LoadDataStores(cancellationToken).ConfigureAwait(false);
        if (!dataStores.HasSucceeded(out var dataStoresValue))
            return dataStores.PassUp<DataflowGraphInputs>();

        var owners = await provider.LoadDataSetSources(cancellationToken).ConfigureAwait(false);
        if (!owners.HasSucceeded(out var ownersValue))
            return owners.PassUp<DataflowGraphInputs>();

        var variations = await provider.LoadVariations(cancellationToken).ConfigureAwait(false);
        if (!variations.HasSucceeded(out var variationsValue))
            return variations.PassUp<DataflowGraphInputs>();

        var pipelines = await PipelineLineageLoader.Read(pipelineProvider, logger, cancellationToken).ConfigureAwait(false);
        if (!pipelines.HasSucceeded(out var pipelinesValue))
            return pipelines.PassUp<DataflowGraphInputs>();

        var paths = nameCategories
            ? await CategoryPaths(provider, DataflowReachability.Owners(pipelinesValue!, ownersValue!), logger, cancellationToken).ConfigureAwait(false)
            : Result<IReadOnlyDictionary<Guid, string?>>.Succeeded(new Dictionary<Guid, string?>());
        if (!paths.HasSucceeded(out var pathsValue))
            return paths.PassUp<DataflowGraphInputs>();

        var inputs = new DataflowGraphInputs(dataSetsValue!, dataStoresValue!, ownersValue!, pipelinesValue!, variationsValue!, pathsValue!);
        DataflowGraphConfigurationProviderLog<DataflowLayerEndpointBase>.Scoped(logger, inputs.Pipelines.Count, inputs.ReachableOwners.Count, dataSetsValue!.Count);
        return Result<DataflowGraphInputs>.Succeeded(inputs);
    }

    // The path of the category each drawn data set sits under, from the DataSet tree read once. A drawn data set that cites a category
    // that is not in the tree is a fault in the store: the load fails rather than draw the node as if it sat under none. A data set no
    // pipeline reaches is not drawn, so it is not checked.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyDictionary<Guid, string?>>> CategoryPaths(
        DataflowGraphConfigurationProvider provider,
        IReadOnlyList<IDataSetImplementationConfiguration> owners,
        ILogger<DataflowLayerEndpointBase> logger,
        CancellationToken cancellationToken)
    {
        var tree = await provider.LoadDataSetCategories(cancellationToken).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null)
            return tree.PassUp<IReadOnlyDictionary<Guid, string?>>();

        var paths = new Dictionary<Guid, string?>();
        foreach (var owner in owners)
        {
            var label = CategoryLinks.Label(treeValue, DataSetCategoryConfiguration.ImplementationName, owner.CategoryId, logger);
            if (!label.HasSucceeded(out var labelValue) || labelValue is null)
                return label.PassUp<IReadOnlyDictionary<Guid, string?>>();

            paths[owner.Id] = labelValue.Path;
        }

        return Result<IReadOnlyDictionary<Guid, string?>>.Succeeded(paths);
    }
}
