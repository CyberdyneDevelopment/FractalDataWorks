using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Data;

/// <summary>
/// The default <see cref="IDataSetResolver"/>: the data set of that name, which is a variation when it is of kind Variation (FDW-2390, FDW-3638).
/// </summary>
/// <remarks>
/// A variation is a data set, so the data set provider answers for both and a name cannot mean two things. A variation's parent views
/// are read through the variation provider.
/// </remarks>
public sealed class DataSetResolver : IDataSetResolver
{
    /// <summary>The most views a chain may hold, the view itself included: the same limit the variation domain refuses a deeper chain at.</summary>
    [ConfigurationPending("FDW-7105")]
    public const int MaxChainDepth = 8;

    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly ILogger<DataSetResolver> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataSetResolver"/> class.</summary>
    /// <param name="dataSets">Reads a data set by name or id.</param>
    /// <param name="variations">Reads a variation by name or id, whatever its kind.</param>
    /// <param name="logger">The logger.</param>
    public DataSetResolver(
        IDataSetConfigurationProvider dataSets, IDataSetVariationConfigurationProvider variations, ILogger<DataSetResolver>? logger)
    {
        _dataSets = dataSets;
        _variations = variations;
        _logger = logger ?? NullLogger<DataSetResolver>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ResolvedDataSet?>> Resolve(string name, CancellationToken cancellationToken = default)
        => Resolve(name, ConfigurationLevels.WholeAggregate, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ResolvedDataSet?>> Resolve(string name, int levels, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Failure.From(DataSetResolverLog<DataSetResolver>.DataSetNameRequired(_logger));

        var read = await _dataSets.Get(name, levels, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<ResolvedDataSet?>();

        if (readValue is null)
            return Result<ResolvedDataSet?>.NoValue();

        // A variation is a data set of kind Variation (FDW-3638), so one read answers for both and a name cannot mean two things.
        return readValue is IDataSetVariationImplementationConfiguration view
            ? await ResolveVariation(name, view, levels, cancellationToken).ConfigureAwait(false)
            : Resolved(name, new ResolvedDataSet(readValue, null, null, []));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ResolvedDataSet?>> ResolveVariation(
        string name, IDataSetVariationImplementationConfiguration view, int levels, CancellationToken cancellationToken)
    {
        var root = await _dataSets.Get(view.BaseDataSetId, levels, cancellationToken).ConfigureAwait(false);
        if (!root.HasSucceeded(out var rootValue))
            return root.PassUp<ResolvedDataSet?>();

        if (rootValue is not { } dataSet)
            return Failure.From(DataSetResolverLog<DataSetResolver>.RootMissing(_logger, name, view.VariationKind, view.BaseDataSetId.ToString("D", CultureInfo.InvariantCulture)));

        var parents = await Parents(name, view, cancellationToken).ConfigureAwait(false);
        if (!parents.HasSucceeded(out var parentsValue))
            return parents.PassUp<ResolvedDataSet?>();

        // The nearest parent is first; a view of the data set itself has none, so it varies the data set.
        var chain = parentsValue!;
        var filters = chain.Reverse().Append(view).Select(link => link.StoredFilters).Where(text => !string.IsNullOrWhiteSpace(text)).Select(text => text!).ToList();
        return Resolved(name, new ResolvedDataSet(dataSet, view, chain.Count == 0 ? dataSet.Name : chain[0].Name, filters));
    }

    // The views above a view, the nearest first. A chain longer than the limit, or one with a view missing, is refused and not cut short:
    // a cut chain would drop a filter and read rows the view is meant to exclude.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IDataSetVariationImplementationConfiguration>>> Parents(
        string name, IDataSetVariationImplementationConfiguration view, CancellationToken cancellationToken)
    {
        var parents = new List<IDataSetVariationImplementationConfiguration>();
        var next = view.ParentVariationId;
        while (next is { } parentId)
        {
            if (parents.Count + 1 >= MaxChainDepth)
                return Failure.From(DataSetResolverLog<DataSetResolver>.ChainTooDeep(_logger, name, view.VariationKind, MaxChainDepth));

            var parent = await _variations.Get(parentId, ConfigurationLevels.RecordOnly, cancellationToken).ConfigureAwait(false);
            if (!parent.HasSucceeded(out var parentValue))
                return parent.PassUp<IReadOnlyList<IDataSetVariationImplementationConfiguration>>();

            if (parentValue is not { } link)
                return Failure.From(DataSetResolverLog<DataSetResolver>.ParentMissing(_logger, name, view.VariationKind, parentId.ToString("D", CultureInfo.InvariantCulture)));

            parents.Add(link);
            next = link.ParentVariationId;
        }

        return Result<IReadOnlyList<IDataSetVariationImplementationConfiguration>>.Succeeded(parents);
    }

    [ReturnsResultCodes]
    private Result<ResolvedDataSet?> Resolved(string name, ResolvedDataSet resolved)
    {
        DataSetResolverLog<DataSetResolver>.Resolved(_logger, name, resolved.Kind);
        return Result<ResolvedDataSet?>.Succeeded(resolved);
    }
}
