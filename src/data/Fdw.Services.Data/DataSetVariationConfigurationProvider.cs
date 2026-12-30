using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>Supplies the data sets that are variations: the data set provider's members of kind Variation (FDW-3638).</summary>
/// <remarks>
/// A variation is a data set stored in <c>data.DataSet</c> and returned by <see cref="IDataSetConfigurationProvider"/> with the rest, so a
/// member read, a save and a retire go through that provider and nothing here owns a row. What this adds is the narrowing to variations and
/// the list reads: by owner, by the data set it varies, by its parent and by its name, which <see cref="DataSetVariationListProvider"/>
/// answers from one view.
/// </remarks>
public sealed class DataSetVariationConfigurationProvider : IDataSetVariationConfigurationProvider
{
    private const string DomainName = "DataSet";

    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly DataSetVariationListProvider _list;
    private readonly ILogger<DataSetVariationConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataSetVariationConfigurationProvider"/> class.</summary>
    /// <param name="dataSets">The data set provider, which holds every kind of data set.</param>
    /// <param name="list">Reads the list of variations.</param>
    /// <param name="logger">Logger for this provider instance.</param>
    public DataSetVariationConfigurationProvider(
        IDataSetConfigurationProvider dataSets,
        DataSetVariationListProvider list,
        ILogger<DataSetVariationConfigurationProvider>? logger)
    {
        _dataSets = dataSets;
        _list = list;
        _logger = logger ?? NullLogger<DataSetVariationConfigurationProvider>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IDataSetVariationImplementationConfiguration?>> Get(string name, CancellationToken ct = default)
        => Get(name, ConfigurationLevels.WholeAggregate, ct);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataSetVariationImplementationConfiguration?>> Get(string name, int levels, CancellationToken ct = default)
        => Narrow(await _dataSets.Get(name, levels, ct).ConfigureAwait(false), name);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IDataSetVariationImplementationConfiguration?>> Get(Guid id, CancellationToken ct = default)
        => Get(id, ConfigurationLevels.WholeAggregate, ct);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataSetVariationImplementationConfiguration?>> Get(Guid id, int levels, CancellationToken ct = default)
        => Narrow(await _dataSets.Get(id, levels, ct).ConfigureAwait(false), id.ToString("D"));

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ConfigurationPage<DataSetVariationDomainConfiguration>>> Get(DomainQuery query, CancellationToken ct = default)
        => _list.Get(query, ct);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<DataSetVariationDomainConfiguration>>> Get(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
        => _list.Get(ids, ct);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Save(IDataSetVariationImplementationConfiguration variation, string name, CancellationToken ct = default)
    {
        DataSetVariationProviderLog<DataSetVariationConfigurationProvider>.Saving(_logger, name);
        var based = await RequireBase(variation, name, ct).ConfigureAwait(false);
        return !based.IsSuccess
            ? based
            : await _dataSets.Save(variation, DomainName, VariationDataSetConfiguration.ImplementationName, name, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Create(IDataSetVariationImplementationConfiguration variation, string name, CancellationToken ct = default)
    {
        DataSetVariationProviderLog<DataSetVariationConfigurationProvider>.Saving(_logger, name);
        var based = await RequireBase(variation, name, ct).ConfigureAwait(false);
        return !based.IsSuccess
            ? based
            : await _dataSets.Create(variation, DomainName, VariationDataSetConfiguration.ImplementationName, name, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Update(IDataSetVariationImplementationConfiguration variation, string name, CancellationToken ct = default)
    {
        DataSetVariationProviderLog<DataSetVariationConfigurationProvider>.Saving(_logger, name);
        var based = await RequireBase(variation, name, ct).ConfigureAwait(false);
        return !based.IsSuccess
            ? based
            : await _dataSets.Update(variation, DomainName, VariationDataSetConfiguration.ImplementationName, name, ct).ConfigureAwait(false);
    }

    // The variation cites the data set it varies by its durable Id with no foreign key (the data set's row is versioned on write, so the Id repeats
    // across versions): the check the key made is made here, before anything is written (FDW-6129).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RequireBase(IDataSetVariationImplementationConfiguration variation, string name, CancellationToken ct)
    {
        var found = await _dataSets.Get(variation.BaseDataSetId, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue)
            ? found.PassUp()
            : foundValue is null
                ? Failure.From(DataSetsResultCodes.CitedDataSetNotFound, _logger, ResultDetails.Create("name", name, "dataSetId", variation.BaseDataSetId.ToString("D"), "citation", "base data set"))
                : Result.Succeeded();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(Guid id, CancellationToken ct = default)
    {
        var found = await Get(id, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp();

        if (foundValue is null)
            return Failure.From(DataSetVariationProviderLog<DataSetVariationConfigurationProvider>.DeleteRefused(_logger, id));

        DataSetVariationProviderLog<DataSetVariationConfigurationProvider>.Retiring(_logger, id);
        return await _dataSets.Delete(id, ct).ConfigureAwait(false);
    }

    // A data set of another kind is not a variation, which is an answer and not a failure: the same as no data set with that name.
    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(read))]
    private Result<IDataSetVariationImplementationConfiguration?> Narrow(Result<IDataSetImplementationConfiguration> read, string key)
    {
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<IDataSetVariationImplementationConfiguration?>();

        if (readValue is null)
            return Result<IDataSetVariationImplementationConfiguration?>.NoValue();

        if (readValue is IDataSetVariationImplementationConfiguration variation)
            return Result<IDataSetVariationImplementationConfiguration?>.Succeeded(variation);

        DataSetVariationProviderLog<DataSetVariationConfigurationProvider>.NotAVariation(_logger, key, readValue.Implementation);
        return Result<IDataSetVariationImplementationConfiguration?>.NoValue();
    }
}
