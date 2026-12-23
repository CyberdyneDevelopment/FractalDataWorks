using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Abstractions.Visualization;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Fdw.Services.Data.Visualization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;


namespace Fdw.Services.Data;

/// <summary>
/// Default implementation of <see cref="IDataSetConfigurationProvider"/>.
/// Merges DataSet configurations from the DB-backed provider and the static TypeCollection.
/// Also provides static Configure/Register/Initialize methods for three-phase DI registration.
/// </summary>
[PlatformServiceProvider(ServiceCategory = "DataSet")]
public sealed class DataSetProvider
{
    // ============================================================
    // Static DI Orchestration (three-phase)
    // ============================================================

    /// <summary>
    /// Phase 1a: Configures IOptions bindings for DataSet configurations.
    /// Call before Build().
    /// </summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <returns>The builder, for chaining.</returns>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    public static IGenericResult<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        }

        if (loggerFactory != null)
        {
            DataStoreTypesLog.ConfiguredDataSetOptionsBindings(loggerFactory.CreateLogger<DataSetProvider>());
        }

        return GenericResult<IHostApplicationBuilder>.Success(builder);
    }

    /// <summary>
    /// Phase 1b: Registers required DataSet infrastructure services.
    /// Call before Build().
    /// </summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    public static IGenericResult<IHostApplicationBuilder> Register(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        }

        var services = builder.Services;

        // The configuration interface resolves to the domain provider; this one is the DataSet
        // domain's platform service provider, and reads through it.
        services.TryAddSingleton<IDataSetConfigurationProvider>(sp => sp.GetRequiredService<DataSetConfigurationProvider>());
        services.TryAddSingleton<IDataSetRecordProvider>(sp => sp.GetRequiredService<DataSetConfigurationProvider>());
        services.TryAddSingleton<IScopableConfigurationProvider<IDataSetImplementationConfiguration>>(sp => sp.GetRequiredService<DataSetConfigurationProvider>());

        // The data set domain is a cited domain: an evaluation, a tag or a variation holds a data set's durable id, and the citation check asks this provider
        // whether it exists (FDW-6221). One line per cited domain, written in this two-type form: TryAddEnumerable tells entries apart by their implementation type, so
        // a factory descriptor must state it (IDomainConfigurationProvider, DataSetConfigurationProvider) or it throws, and a second Register adds nothing.
        // The factory hands out the one provider instance the rest of the host reads through.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDomainConfigurationProvider, DataSetConfigurationProvider>(sp => sp.GetRequiredService<DataSetConfigurationProvider>()));
        services.TryAddSingleton<ICitedConfigurations, CitedConfigurations>();

        services.TryAddSingleton<DataSetProvider>(sp =>
            new DataSetProvider(
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<DataSetProvider>(),
                sp.GetRequiredService<IDataSetConfigurationProvider>()));

        services.TryAddSingleton<IDataSetBuilder>(sp =>
            new DataSetBuilder(sp.GetService<ILogger<DataSetBuilder>>()));

        services.TryAddSingleton<IDataSetProvider>(sp =>
            new DataSetRuntimeProvider(
                sp.GetRequiredService<IDataSetConfigurationProvider>(),
                sp.GetRequiredService<IDataSetBuilder>(),
                sp.GetService<ILogger<DataSetRuntimeProvider>>()));

        services.TryAddScoped<IStatSetService, StatSetService>();

        if (loggerFactory != null)
        {
            DataStoreTypesLog.RegisteredDataSetInfrastructure(loggerFactory.CreateLogger<DataSetProvider>());
        }

        return GenericResult<IHostApplicationBuilder>.Success(builder);
    }

    /// <summary>
    /// Phase 2: Initializes DataSet infrastructure.
    /// Call after Build().
    /// </summary>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">Optional logger factory.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    public static IGenericResult<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return GenericResult<IHost>.Success(host);
        }

        var logger = loggerFactory is null
            ? host.Services.GetRequiredService<ILoggerFactory>().CreateLogger<DataSetProvider>()
            : loggerFactory.CreateLogger<DataSetProvider>();

        DataSetTypesLog.DataSetTypesInitializedNoConfig(logger, DataSetTypes.All().Count);
    
        return GenericResult<IHost>.Success(host);
    }

    // ============================================================
    // Instance Members
    // ============================================================

    private readonly ILogger<DataSetProvider> _logger;
    private readonly IDataSetConfigurationProvider? _configurationProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="DataSetProvider"/>.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="configurationProvider">Optional DataSet configuration provider for DB-backed lookups.</param>
    public DataSetProvider(
        ILogger<DataSetProvider>? logger,
        IDataSetConfigurationProvider? configurationProvider = null)
    {
        _logger = logger ?? NullLogger<DataSetProvider>.Instance;
        _configurationProvider = configurationProvider;
    }

    /// <summary>Reads the data set with the given name.</summary>
    /// <param name="name">The data set's name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The data set; DataSetNotFound when the read succeeded and found none; or the failure of the read itself.</returns>
    public async Task<IGenericResult<IDataSetImplementationConfiguration>> Get(string name, CancellationToken cancellationToken = default)
    {
        DataSetProviderLog.TraceGetDataSetEntry(_logger, name);

        if (string.IsNullOrWhiteSpace(name))
        {
            return GenericResult<IDataSetImplementationConfiguration>.Failure(
                DataServiceResultCodes.ByName("DataSetNameRequired"), _logger);
        }

        // Why three answers (FDW-3630): a read that failed is returned with its own code and messages, and a provider with no configuration source cannot answer; only a read that
        // succeeded and found nothing is DataSetNotFound, so a failed read is never reported to the caller as a missing data set.
        if (_configurationProvider is null)
            return GenericResult<IDataSetImplementationConfiguration>.Failure(DataSetProviderLog.ConfigurationProviderMissing(_logger));

        var configResult = await _configurationProvider.Get(name, cancellationToken).ConfigureAwait(false);
        if (configResult.IsFailure)
            return GenericResult<IDataSetImplementationConfiguration>.Failure(
                new[] { DataSetProviderLog.DataSetReadFailed(_logger, name, configResult.FailureReason().Message) }.Concat(configResult.Messages));

        if (configResult.Value != null)
        {
            DataSetProviderLog.DataSetRetrieved(_logger, name);
            return configResult;
        }

        return GenericResult<IDataSetImplementationConfiguration>.Failure(
            DataServiceResultCodes.ByName("DataSetNotFound"),
            _logger,
            ResultDetails.Create().With("DataSetName", name));
    }

    /// <summary>Reads the data set with the given Id.</summary>
    /// <param name="id">The data set's Id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The data set; DataSetNotFound when the read succeeded and found none; or the failure of the read itself.</returns>
    public async Task<IGenericResult<IDataSetImplementationConfiguration>> Get(Guid id, CancellationToken cancellationToken = default)
    {
        DataSetProviderLog.TraceGetDataSetByIdEntry(_logger, id);

        // Why three answers: see Get(string) (FDW-3630).
        if (_configurationProvider is null)
            return GenericResult<IDataSetImplementationConfiguration>.Failure(DataSetProviderLog.ConfigurationProviderMissing(_logger));

        var configResult = await _configurationProvider.Get(id, cancellationToken).ConfigureAwait(false);
        if (configResult.IsFailure)
            return GenericResult<IDataSetImplementationConfiguration>.Failure(
                new[] { DataSetProviderLog.DataSetReadByIdFailed(_logger, id, configResult.FailureReason().Message) }.Concat(configResult.Messages));

        if (configResult.Value != null)
        {
            DataSetProviderLog.DataSetRetrievedById(_logger, id, "configurationProvider");
            return configResult;
        }

        return GenericResult<IDataSetImplementationConfiguration>.Failure(
            DataServiceResultCodes.ByName("DataSetNotFound"),
            _logger,
            ResultDetails.Create().With("DataSetId", id));
    }

    /// <summary>Reads every data set.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The data sets, empty when there are none; or the failure of the read, never an empty list in its place.</returns>
    public async Task<IGenericResult<IReadOnlyList<IDataSetImplementationConfiguration>>> Get(CancellationToken cancellationToken = default)
    {
        DataSetProviderLog.TraceGetAllDataSetsEntry(_logger);

        // Why a failed read is returned and not answered as an empty list (FDW-3630): the list is the data sets that exist, so an empty one says there are none, and the caller
        // cannot tell a store that holds none from a store that could not be read. A provider that was never given the configuration source cannot answer at all.
        if (_configurationProvider is null)
            return GenericResult<IReadOnlyList<IDataSetImplementationConfiguration>>.Failure(DataSetProviderLog.ConfigurationProviderMissing(_logger));

        var dbResult = await _configurationProvider.Get(cancellationToken).ConfigureAwait(false);
        if (!dbResult.IsSuccess || dbResult.Value is null)
            return GenericResult<IReadOnlyList<IDataSetImplementationConfiguration>>.Failure(
                new[] { DataSetProviderLog.CfgDataSetLoadFailed(_logger, dbResult.NoValueReason().Message) }.Concat(dbResult.Messages));

        var dataSets = new List<IDataSetImplementationConfiguration>(dbResult.Value);

        DataSetProviderLog.AllDataSetsRetrieved(_logger, dataSets.Count);
        return GenericResult<IReadOnlyList<IDataSetImplementationConfiguration>>.Success(dataSets.AsReadOnly());
    }

    // ============================================================
    // Validation helpers
    // ============================================================

    /// <summary>
    /// Validates the basic structural properties of a DataSet configuration.
    /// </summary>
    /// <param name="configuration">The configuration to validate.</param>
    /// <returns>Success if valid; failure with a structured message otherwise.</returns>
    public IGenericResult ValidateDataSet(IDataSetImplementationConfiguration configuration)
    {
        var propertiesResult = ValidateDataSetProperties(configuration);
        if (!propertiesResult.IsSuccess)
            return propertiesResult;

        var keyFieldsResult = ValidateKeyFieldsExist(configuration);
        if (!keyFieldsResult.IsSuccess)
            return keyFieldsResult;

        return ValidateDataSetSources(configuration);
    }

    private IGenericResult ValidateDataSetProperties(IDataSetImplementationConfiguration configuration)
    {
        if (configuration == null)
        {
            return GenericResult.Failure(
                DataServiceResultCodes.ByName("DataSetConfigurationRequired"), _logger);
        }

        if (string.IsNullOrWhiteSpace(configuration.Name))
        {
            return GenericResult.Failure(
                DataServiceResultCodes.ByName("DataSetNameRequired"), _logger);
        }

        if (configuration.Fields == null || configuration.Fields.Count == 0)
        {
            return GenericResult.Failure(
                DataServiceResultCodes.ByName("DataSetFieldsRequired"), _logger);
        }

        if (configuration.Sources == null || configuration.Sources.Count == 0)
        {
            return GenericResult.Failure(
                DataServiceResultCodes.ByName("DataSetSourcesRequired"), _logger);
        }

        return GenericResult.Success();
    }

    private static IGenericResult ValidateKeyFieldsExist(IDataSetImplementationConfiguration configuration)
        => GenericResult.Success();

    private IGenericResult ValidateDataSetSources(IDataSetImplementationConfiguration configuration)
    {
        foreach (var source in configuration.Sources)
        {
            if (source.FieldMappingIds == null || source.FieldMappingIds.Count == 0)
            {
                return GenericResult.Failure(
                    DataServiceResultCodes.ByName("SourceNoFieldMappings"),
                    _logger,
                    ResultDetails.Create().With("SourceName", source.SourceName));
            }
        }

        return GenericResult.Success();
    }

}
