using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Default implementation of <see cref="IDataSetProvider"/>.
/// Resolves DataSet configurations via <see cref="IDataSetConfigurationProvider"/> and
/// builds live <see cref="IDataSet"/> runtimes via <see cref="IDataSetBuilder"/>.
/// </summary>
public sealed class DataSetRuntimeProvider : IDataSetProvider
{
    private readonly IDataSetConfigurationProvider _configurationProvider;
    private readonly IDataSetBuilder _factory;
    private readonly ILogger<DataSetRuntimeProvider> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="DataSetRuntimeProvider"/>.
    /// </summary>
    /// <param name="configurationProvider">Provides DataSet configuration records.</param>
    /// <param name="factory">Creates live DataSet runtimes from configuration records.</param>
    /// <param name="logger">Optional logger instance.</param>
    public DataSetRuntimeProvider(
        IDataSetConfigurationProvider configurationProvider,
        IDataSetBuilder factory,
        ILogger<DataSetRuntimeProvider>? logger = null)
    {
        _configurationProvider = configurationProvider;
        _factory = factory;
        _logger = logger ?? NullLogger<DataSetRuntimeProvider>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataSet>> Get(string name, CancellationToken cancellationToken = default)
    {
        DataSetRuntimeProviderLog<DataSetRuntimeProvider>.TraceGet(_logger, name);

        if (string.IsNullOrWhiteSpace(name))
        {
            return Failure.From(DataServiceResultCodes.ByName("DataSetNameRequired"), _logger);
        }

        var configResult = await _configurationProvider.Get(name, cancellationToken).ConfigureAwait(false);
        // The domain provider answers a row that is not configured with a None; that, and only that, is a data set that is not there.
        if (configResult.IsCancelled)
            return configResult.PassUp<IDataSet>();

        if (configResult.IsNone)
        {
            return Failure.From(
                DataServiceResultCodes.ByName("DataSetNotFound"),
                _logger,
                ResultDetails.Create().With("DataSetName", name));
        }

        if (!configResult.HasSucceeded(out var configValue))
        {
            DataSetRuntimeProviderLog<DataSetRuntimeProvider>.ConfigurationNotFound(_logger, name);
            return configResult.PassUp<IDataSet>();
        }

        var configured = _factory.Configure(configValue!);
        if (!configured.IsSuccess)
            return configured.PassUp<IDataSet>();

        var buildResult = await _factory.Build(cancellationToken).ConfigureAwait(false);
        if (buildResult.IsCancelled)
            return buildResult.PassUp<IDataSet>();

        if (buildResult.IsNone)
            return Failure.From(DataSetRuntimeProviderLog<DataSetRuntimeProvider>.BuildFailed(_logger, name));

        if (!buildResult.IsSuccess)
            return buildResult;

        DataSetRuntimeProviderLog<DataSetRuntimeProvider>.Retrieved(_logger, name);
        return buildResult;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataSet>> Get(Guid id, CancellationToken cancellationToken = default)
    {
        DataSetRuntimeProviderLog<DataSetRuntimeProvider>.TraceGetById(_logger, id);

        var configResult = await _configurationProvider.Get(id, cancellationToken).ConfigureAwait(false);
        // See Get(string): a configuration read that answers a None is a data set that is not there.
        if (configResult.IsCancelled)
            return configResult.PassUp<IDataSet>();

        if (configResult.IsNone)
        {
            return Failure.From(
                DataServiceResultCodes.ByName("DataSetNotFound"),
                _logger,
                ResultDetails.Create().With("DataSetId", id));
        }

        if (!configResult.HasSucceeded(out var configValue))
        {
            DataSetRuntimeProviderLog<DataSetRuntimeProvider>.ConfigurationNotFoundById(_logger, id);
            return configResult.PassUp<IDataSet>();
        }

        var configured = _factory.Configure(configValue!);
        if (!configured.IsSuccess)
            return configured.PassUp<IDataSet>();

        var buildResult = await _factory.Build(cancellationToken).ConfigureAwait(false);
        if (buildResult.IsCancelled)
            return buildResult.PassUp<IDataSet>();

        if (buildResult.IsNone)
            return Failure.From(DataSetRuntimeProviderLog<DataSetRuntimeProvider>.BuildFailed(_logger, configValue!.Name));

        if (!buildResult.IsSuccess)
            return buildResult;

        DataSetRuntimeProviderLog<DataSetRuntimeProvider>.RetrievedById(_logger, id);
        return buildResult;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IDataSet>>> Get(CancellationToken cancellationToken = default)
    {
        DataSetRuntimeProviderLog<DataSetRuntimeProvider>.TraceGetAll(_logger);

        var allConfigsResult = await _configurationProvider.Get(cancellationToken).ConfigureAwait(false);
        if (allConfigsResult.IsCancelled)
            return allConfigsResult.PassUp<IReadOnlyList<IDataSet>>();

        if (allConfigsResult.IsNone)
            return Failure.From(DataSetRuntimeProviderLog<DataSetRuntimeProvider>.AllConfigsLoadFailed(_logger));

        if (!allConfigsResult.HasSucceeded(out var allConfigs))
            return allConfigsResult.PassUp<IReadOnlyList<IDataSet>>();

        var dataSets = new List<IDataSet>(allConfigs!.Count);
        var leftOut = new List<IGenericMessage>();
        foreach (var config in allConfigs!)
        {
            var configured = _factory.Configure(config);
            if (configured.IsCancelled)
                return configured.PassUp<IReadOnlyList<IDataSet>>();

            if (!configured.IsSuccess)
            {
                leftOut.Add(LeftOutListMemberMessage.Of(config.Name, config.Implementation, configured));
                continue;
            }

            var buildResult = await _factory.Build(cancellationToken).ConfigureAwait(false);
            if (buildResult.IsCancelled)
            {
                // A cancel: the load did not finish, so no list is answered, and it passes up whole (FDW-7070).
                return buildResult.PassUp<IReadOnlyList<IDataSet>>();
            }

            if (buildResult.HasSucceeded(out var dataSet) && dataSet is not null)
            {
                dataSets.Add(dataSet);
            }
            else
            {
                leftOut.Add(LeftOutListMemberMessage.Of(config.Name, config.Implementation, buildResult.PassUp()));
            }
        }

        if (leftOut.Count > 0)
        {
            DataSetRuntimeProviderLog<DataSetRuntimeProvider>.SomeBuildsFailed(_logger, leftOut.Count, allConfigs!.Count);
        }

        DataSetRuntimeProviderLog<DataSetRuntimeProvider>.AllRetrieved(_logger, dataSets.Count);
        return Result<IReadOnlyList<IDataSet>>.Succeeded(dataSets.AsReadOnly(), [.. leftOut]);
    }
}
