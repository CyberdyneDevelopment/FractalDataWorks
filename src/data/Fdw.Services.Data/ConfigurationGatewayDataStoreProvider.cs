using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Configuration.Abstractions;
using Fdw.Conventions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Data;

/// <summary>
/// Server-side <see cref="IDataStoreProvider"/>. ConfigurationDb-shipped stores (the bounded schema tree
/// built from <c>configurationSchema.json</c>) are returned directly from
/// <see cref="IConfigurationGateway.DataStores"/> — a shortcut that avoids recursing back into the
/// gateway. Every other DataStore is composed and built by the connection-agnostic
/// <see cref="ConfiguredDataStoreProvider"/> core (Paths → Containers → Fields via the per-transport
/// <c>IDataStoreBuilder</c>); this class then merges ConfigurationDb's own stores into the full-tree
/// result so any endpoint targeting either set resolves correctly.
/// Also provides static Configure/Register/Initialize methods for three-phase DI registration.
/// </summary>
[PlatformServiceProvider(ServiceCategory = "DataStore")]
public sealed class ConfigurationGatewayDataStoreProvider : IDataStoreProvider
{
    // ============================================================
    // Static DI Orchestration (moved from DataStoreTypes)
    // ============================================================

    /// <summary>
    /// Phase 1a: Configures IOptions bindings for DataStore configurations.
    /// Call before Build(). Configuration source must be added BEFORE calling this method.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    [ReturnsResultCodes]
    public static Result<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }


        builder.Services.Configure<List<DataPathConfiguration>>(
            builder.Configuration.GetSection("DataStores:DataPath"));
        builder.Services.Configure<List<DataContainerConfiguration>>(
            builder.Configuration.GetSection("DataStores:DataContainer"));
        builder.Services.Configure<List<DataContainerFieldConfiguration>>(
            builder.Configuration.GetSection("DataStores:DataContainerField"));

        var logger = loggerFactory?.CreateLogger(typeof(ConfigurationGatewayDataStoreProvider)).ForOwner<ConfigurationGatewayDataStoreProvider>() ?? NullLogger<ConfigurationGatewayDataStoreProvider>.Instance;
        DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.ConfiguredOptionsBindings(logger);

        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>
    /// Phase 1b: Registers required services (factories) for all data store types.
    /// Call before Build().
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    [ReturnsResultCodes]
    public static Result<IHostApplicationBuilder> Register(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        var services = builder.Services;

        services.TryAddSingleton<IDataStoreBuilderSelector, DataStoreTypesBuilderSelector>();
        services.TryAddSingleton<ConfiguredDataStoreProvider>(sp => new ConfiguredDataStoreProvider(
            sp.GetService<ILogger<ConfiguredDataStoreProvider>>(),
            sp.GetRequiredService<DataStoreConfigurationProvider>(),
            sp.GetRequiredService<IDataStoreBuilderSelector>()));

        // The judgment of a container the caller's recorded read did not find, and the lookup a pipeline run makes of one that is not recorded (FDW-7988).
        // The policy is the settings service type's; a host without it starts, and a judgment there fails with a coded message.
        services.TryAddSingleton<IUnrecordedContainerJudgment>(sp => new UnrecordedContainerJudgment(
            sp.GetRequiredService<IDataStoreConfigurationProvider>(),
            sp.GetService<IUnrecordedContainerPolicy>(),
            sp.GetRequiredService<IAuthenticationContextAccessor>(),
            sp.GetService<ILogger<UnrecordedContainerJudgment>>()));
        services.TryAddSingleton<IUnrecordedContainerLookup>(sp => new UnrecordedContainerLookup(
            sp.GetRequiredService<IUnrecordedContainerJudgment>(),
            sp.GetRequiredService<IDataStoreConfigurationProvider>(),
            sp.GetRequiredService<IConnectionConfigurationProvider>(),
            sp.GetRequiredService<IConnectionProvider>(),
            sp.GetRequiredService<ConfiguredDataStoreProvider>(),
            sp.GetService<ILogger<UnrecordedContainerLookup>>()));

        services.AddSingleton<ConfigurationGatewayDataStoreProvider>(sp =>
        {
            var providerLogger = sp.GetRequiredService<ILoggerFactory>().CreateLogger<ConfigurationGatewayDataStoreProvider>();
            var coreProvider = sp.GetRequiredService<ConfiguredDataStoreProvider>();
            var configProvider = sp.GetRequiredService<DataStoreConfigurationProvider>();
            var gatewayProvider = sp.GetRequiredService<IConfigurationGatewayProvider>();

            // Lazy: the lookup is built on the connection and settings services, which the store provider must not wait on when it is first resolved.
            return new ConfigurationGatewayDataStoreProvider(
                providerLogger, coreProvider, configProvider, gatewayProvider, new Lazy<IUnrecordedContainerLookup?>(() => sp.GetService<IUnrecordedContainerLookup>()));
        });
        services.AddSingleton<IDataStoreProvider>(sp => sp.GetRequiredService<ConfigurationGatewayDataStoreProvider>());



        // Register runs pre-Build, so there is no container to resolve a logger from — the factory the
        // host hands in is the only source available in this phase.
        var logger = loggerFactory?.CreateLogger(typeof(ConfigurationGatewayDataStoreProvider)).ForOwner<ConfigurationGatewayDataStoreProvider>() ?? NullLogger<ConfigurationGatewayDataStoreProvider>.Instance;
        DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.RegisteredInfrastructureServices(logger);

        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>
    /// Phase 2: Initializes by registering factories and configurations with the DataStoreProvider.
    /// Call after Build().
    /// </summary>
    /// <remarks>
    /// Normalized to a synchronous <c>void</c> signature so <c>[PlatformServiceProvider]</c> matches the
    /// same three-phase shape every collected domain declares — the actual work (async config load) is in
    /// <see cref="LoadStores"/>, blocked-on here exactly once at startup.
    /// </remarks>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return Result<IHost>.Succeeded(host);
        }

        using var scope = host.Services.CreateScope();
        // Resolved so the provider is built at startup and a registration fault in it stops the host here.
        scope.ServiceProvider.GetRequiredService<IDataStoreProvider>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<ConfigurationGatewayDataStoreProvider>>();

        // Why the kinds are attached here (FDW-3863): a data store row names its kind, and composing the store needs the kind's implementation provider on the domain provider. The
        // DataStoreService domain attaches them in its own Initialize, but "DataStore" sorts before "DataStoreService" in the generated category order, so that had not run yet when the
        // stores were loaded and every store failed to compose. The attach is idempotent, so the later one is harmless.
        var attached = DataDomainRegistrations.AttachDataStoreKinds(scope.ServiceProvider);
        if (!attached.IsSuccess)
        {
            return attached.PassUp<IHost>();
        }

        // The elevation is opened and closed around this read, by the domain that needs it: a
        // boot-time load has no ClaimsPrincipal and no TenantId, so under the RLS predicates it
        // resolves to the deny-everywhere principal and reads nothing. Scoping it here rather than
        // in the host keeps the window to the load itself, and no host has to know to do it.
        using (new SystemAuthenticationContextScope(
            scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>()))
        {
#pragma warning disable VSTHRD002
            var loaded = LoadStores(scope.ServiceProvider, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
            if (!loaded.IsSuccess)
            {
                return loaded.PassUp<IHost>();
            }
        }

        return Result<IHost>.Succeeded(host);
    }

    [ConventionOverride(MaxCyclomaticComplexity = 25)]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> LoadStores(
        IServiceProvider services,
        ILogger<ConfigurationGatewayDataStoreProvider> logger,
        CancellationToken cancellationToken)
    {
        var configProvider = services.GetRequiredService<DataStoreConfigurationProvider>();
        // The structure without the descriptions (FDW-10803): nothing here shows one, and a broken text or an unset language must not stop the host.
        var configResult = await configProvider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!configResult.HasSucceeded(out var config))
        {
            DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.OptionsBindingSummary(logger, 0, 0, 0, 0);
            return configResult.Caused(DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.ContainerCreationFailed(logger, "all", "Initialize", configResult.IsFailure ? configResult.FailureReason().Message : configResult.CurrentMessage ?? string.Empty)).WithoutValue();
        }

        // A data store that cannot be composed from its rows fails the load: the header row alone has no paths or containers, so keeping it would list a store that nothing can use.
        var dataStores = new List<Fdw.Services.Connections.IDataStoreImplementationConfiguration>();
        foreach (var shallow in config!)
        {
            if (string.IsNullOrWhiteSpace(shallow.Name)) continue;
            // By Id: this read sees every tenant's stores, and two tenants may use one name (FDW-10875).
            var composed = await configProvider.Get(shallow.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!composed.HasSucceeded(out var composedValue))
            {
                return composed.Caused(DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.ContainerCreationFailed(logger, shallow.Name, "Initialize", (composed.IsFailure ? composed.FailureReason().Message : composed.CurrentMessage ?? string.Empty))).WithoutValue();
            }

            if (composedValue is null)
            {
                return Failure.From(DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.DataStoreComposedNothing(logger, shallow.Name));
            }

            dataStores.Add(composedValue);
        }

        var dataPaths = dataStores.SelectMany(ds => ds.Paths ?? []).ToList();
        var dataContainers = dataPaths.SelectMany(p => p.Containers ?? []).ToList();
        var dataContainerFields = dataContainers.SelectMany(c => c.Fields ?? []).ToList();

        DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.OptionsBindingSummary(logger, dataStores.Count, dataPaths.Count, dataContainers.Count, dataContainerFields.Count);

        var storeNames = dataStores.Where(d => !string.IsNullOrWhiteSpace(d.Name)).Select(d => d.Name);
        DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.AvailableDataStoreNames(logger, string.Join(", ", storeNames));

        var containerNames = dataContainers.Where(c => !string.IsNullOrWhiteSpace(c.Name)).Select(c => c.Name);
        DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.AvailableContainerNames(logger, string.Join(", ", containerNames));

        foreach (var ds in dataStores.Where(d => !string.IsNullOrWhiteSpace(d.Name)))
        {
            if (string.IsNullOrEmpty(ds.Implementation))
            {
                DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.DataStoreMissingImplementation(logger, ds.Name);
                continue;
            }

            DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.DataStoreLoaded(logger, ds.Id, ds.Name, ds.Implementation);
        }

        foreach (var path in dataPaths.Where(p => !string.IsNullOrWhiteSpace(p.Name)))
        {
            DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.DataPathLoaded(logger, path.Id, path.Name);
        }

        foreach (var container in dataContainers.Where(c => !string.IsNullOrWhiteSpace(c.Name)))
        {
            DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.DataContainerLoaded(logger, container.Id, container.Name);
        }

        foreach (var field in dataContainerFields.Where(f => !string.IsNullOrWhiteSpace(f.Name)))
        {
            DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.FieldLoaded(logger, field.Id, field.Name, field.DataType ?? string.Empty);
        }

        foreach (var ds in dataStores.Where(d => !string.IsNullOrWhiteSpace(d.Name)))
        {
            var pathNameList = string.Join(", ", (ds.Paths ?? []).Select(sp => sp.Name));
            DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.DataStoreHierarchy(logger, ds.Name, ds.Id, pathNameList);

            foreach (var path in (ds.Paths ?? []))
            {
                var containerNameList = string.Join(", ", (path.Containers ?? []).Select(pc => pc.Name));
                DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.PathHierarchy(logger, path.Name, path.Id, containerNameList);

                foreach (var container in (path.Containers ?? []))
                {
                    DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.ContainerQualifiedName(logger, ds.Name, path.Name, container.Name);
                }
            }
        }

        DataStoreTypesLog<ConfigurationGatewayDataStoreProvider>.DataStoreTypesInitialized(logger, DataStoreTypes.All().Count, dataStores.Count(c => !string.IsNullOrWhiteSpace(c.Name)));
        return Result.Succeeded();
    }

    // ============================================================
    // Instance Members
    // ============================================================

    private readonly ILogger<ConfigurationGatewayDataStoreProvider> _logger;

    private readonly ConfiguredDataStoreProvider _coreProvider;

    private readonly IDomainConfigurationProvider<IDataStoreImplementationConfiguration> _dataStoreConfigProvider;

    private static string ConfigurationConnectionName => PlatformConnection.Name;

    private readonly IConfigurationGatewayProvider? _gatewayProvider;

    private readonly Lazy<IUnrecordedContainerLookup?>? _unrecorded;

    private const string AllStores = "all stores";

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfigurationGatewayDataStoreProvider"/> class.
    /// </summary>
    /// <remarks>A provider built with this constructor answers recorded containers only: a pipeline run's lookup of a table that is not recorded (FDW-7988) is wired by the registration.</remarks>
    public ConfigurationGatewayDataStoreProvider(
        ILogger<ConfigurationGatewayDataStoreProvider> logger,
        ConfiguredDataStoreProvider coreProvider,
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> dataStoreConfigProvider,
        IConfigurationGatewayProvider? gatewayProvider = null)
        : this(logger, coreProvider, dataStoreConfigProvider, gatewayProvider, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfigurationGatewayDataStoreProvider"/> class that looks a table that is not recorded up for a pipeline run
    /// (FDW-7988).
    /// </summary>
    internal ConfigurationGatewayDataStoreProvider(
        ILogger<ConfigurationGatewayDataStoreProvider> logger,
        ConfiguredDataStoreProvider coreProvider,
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> dataStoreConfigProvider,
        IConfigurationGatewayProvider? gatewayProvider,
        Lazy<IUnrecordedContainerLookup?>? unrecorded)
    {
        _logger = logger ?? NullLogger<ConfigurationGatewayDataStoreProvider>.Instance;
        _coreProvider = coreProvider;
        _dataStoreConfigProvider = dataStoreConfigProvider;
        _gatewayProvider = gatewayProvider;
        _unrecorded = unrecorded;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A store the host declared is answered from the gateway's own stores, as <see cref="Get(string, CancellationToken)"/> does. Any other is its
    /// row, read as the caller, so one the caller cannot see is not found (FDW-4253): the tree is not built to say so.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreReference>> GetReference(string name, CancellationToken cancellationToken = default)
    {
        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.TraceGetDataStoreEntry(_logger, name);

        if (_gatewayProvider is not null)
        {
            var gw = _gatewayProvider.Get(ConfigurationConnectionName);
            if (!gw.HasSucceeded(out var gwValue) || gwValue is null)
                return gw.PassUp<DataStoreReference>();

            var gwStore = gwValue.DataStores.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (gwStore is not null)
                return Result<DataStoreReference>.Succeeded(new DataStoreReference(gwStore.Name, gwStore.ConnectionId, gwStore.DeclaredByHost));
        }

        return await _coreProvider.GetReference(name, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataStore>> Get(string name, CancellationToken cancellationToken = default)
    {
        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.TraceGetDataStoreEntry(_logger, name);

        if (_gatewayProvider is not null)
        {
            var gw = _gatewayProvider.Get(ConfigurationConnectionName);
            if (!gw.HasSucceeded(out var gwValue) || gwValue is null)
                return gw.PassUp<IDataStore>();

            var gwStore = gwValue.DataStores.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (gwStore is not null)
            {
                DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.DataStoreRetrieved(_logger, name);
                return Result<IDataStore>.Succeeded(gwStore);
            }

            // Built once for the caller's partition and kept until a container the build read is written, not on
            // every command (FDW-992). The build composes the store from reads through this same gateway, which
            // is how it knows what to drop the store on. A host whose gateway offers no such cache, or that has
            // no gateway at all, builds as it always did.
            if (gwValue is IDerivedConfigurationCache derived)
            {
                return await derived.Derive(
                    name, () => _coreProvider.Get(name, cancellationToken), HasContainers, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        return await _coreProvider.Get(name, cancellationToken).ConfigureAwait(false);
    }

    // A store built while the caller could see none of its configuration has no containers and describes
    // nothing; kept, that would last as long as the cache does.
    private static bool HasContainers(IDataStore store) => store.Paths.Any(path => path.Containers.Count > 0);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IDataStore>>> Get(CancellationToken cancellationToken = default)
    {
        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.TraceGetAllDataStoresEntry(_logger);
        var stores = await Load(cancellationToken).ConfigureAwait(false);
        if (!stores.HasSucceeded(out var storesValue))
            return stores;

        // Load answers a success only with the list it built (a new List of the stores, possibly empty), never with no value, so there is no absence to pass on here.
        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.AllDataStoresRetrieved(_logger, storesValue!.Count);
        return stores;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataStore>> Get(Guid id, CancellationToken cancellationToken = default)
    {
        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.TraceGetDataStoreByIdEntry(_logger, id);
        var name = await ConfiguredDataStoreProvider.NameOf(_dataStoreConfigProvider, id, _logger, cancellationToken).ConfigureAwait(false);

        // Only a row that is not there is "not found" here; a failed read and a row without a name keep their own failure (FDW-5875).
        if (name.IsFailure && FailureCategory.IsMissing(name))
        {
            return name.Chain(DataServiceResultCodes.ByName("DataStoreNotFound"), _logger, ResultDetails.Create().With("DataStoreId", id)).PassUp<IDataStore>();
        }

        if (!name.HasSucceeded(out var nameValue) || nameValue is not { } storeName)
            return name.PassUp<IDataStore>();

        return await Get(storeName, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataNodePath>> Get(string dataStoreName, string pathName, CancellationToken cancellationToken = default)
    {
        var storeResult = await Get(dataStoreName, cancellationToken).ConfigureAwait(false);
        if (!storeResult.HasSucceeded(out var store) || store is null) return storeResult.PassUp<IDataNodePath>();

        var pathResult = store.Path(pathName);
        if (!pathResult.HasSucceeded(out _))
            DataStoreLoaderLog<ConfigurationGatewayDataStoreProvider>.PathNotFoundAddressed(_logger, pathName, dataStoreName);

        return pathResult;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IDataContainer>> Get(string dataStoreName, string pathName, string containerName, CancellationToken cancellationToken = default)
        => Get(dataStoreName, pathName, containerName, [], cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// A store the host declared is walked from the gateway's own tree. Any other builds the containers named and no others (FDW-4328), kept for the
    /// caller until a table it read is written, under a key of its own: the result is a container and is never kept as the store, whose tree is the
    /// complete child set.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataContainer>> Get(
        string dataStoreName, string pathName, string containerName, IReadOnlyCollection<string> joinedContainers, CancellationToken cancellationToken = default)
    {
        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.TraceGetDataStoreEntry(_logger, dataStoreName);

        if (_gatewayProvider is not null)
        {
            var gw = _gatewayProvider.Get(ConfigurationConnectionName);
            if (!gw.HasSucceeded(out var gwValue) || gwValue is null)
                return gw.PassUp<IDataContainer>();

            var gwStore = gwValue.DataStores.FirstOrDefault(s => string.Equals(s.Name, dataStoreName, StringComparison.OrdinalIgnoreCase));
            if (gwStore is not null)
                return Located(gwStore.Path(pathName), pathName, containerName, dataStoreName);

            if (gwValue is IDerivedConfigurationCache derived)
            {
                var names = new[] { containerName }.Concat(joinedContainers).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal);
                var kept = string.Join("|", dataStoreName, pathName, string.Join(",", names));
                var recorded = await derived.Derive(
                    kept,
                    () => _coreProvider.Get(dataStoreName, pathName, containerName, joinedContainers, cancellationToken),
                    _ => true,
                    cancellationToken).ConfigureAwait(false);
                return await OrUnrecorded(dataStoreName, pathName, containerName, recorded, cancellationToken).ConfigureAwait(false);
            }
        }

        var read = await _coreProvider.Get(dataStoreName, pathName, containerName, joinedContainers, cancellationToken).ConfigureAwait(false);
        return await OrUnrecorded(dataStoreName, pathName, containerName, read, cancellationToken).ConfigureAwait(false);
    }

    // A container the recorded read did not find is looked up for the pipeline run whose work is running here, and held for that run only (FDW-7988). Outside a
    // run, for a store the host declared (answered above), for a read that broke and for a provider built without the lookup, the recorded answer stands.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(recorded))]
    private async Task<Result<IDataContainer>> OrUnrecorded(
        string dataStoreName, string pathName, string containerName, Result<IDataContainer> recorded, CancellationToken cancellationToken)
    {
        if (recorded.HasSucceeded(out _) || !FailureCategory.IsMissing(recorded) || RunContainers.Current is not { } run || _unrecorded?.Value is not { } lookup)
            return recorded;

        return await run.Hold(
            string.Join("|", dataStoreName, pathName, containerName),
            token => lookup.Resolve(run.ExecutionId, dataStoreName, pathName, containerName, recorded, token),
            cancellationToken).ConfigureAwait(false);
    }

    // The container a store holds in a path, with the failure logged as it is when the whole store is walked.
    [ReturnsResultCodeRange(30000, 39999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsCodesOfArgument(nameof(pathResult))]
    private Result<IDataContainer> Located(Result<IDataNodePath> pathResult, string pathName, string containerName, string dataStoreName)
    {
        if (!pathResult.HasSucceeded(out var path) || path is null)
        {
            DataStoreLoaderLog<ConfigurationGatewayDataStoreProvider>.PathNotFoundAddressed(_logger, pathName, dataStoreName);
            return pathResult.PassUp<IDataContainer>();
        }

        var containerResult = path.Container(containerName);
        if (!containerResult.HasSucceeded(out _))
            DataStoreLoaderLog<ConfigurationGatewayDataStoreProvider>.ContainerNotFoundInPathAddressed(_logger, containerName, pathName, dataStoreName);

        return containerResult;
    }

    // ============================================================
    // Load — builds the Data.Abstractions.IDataStore tree
    // ============================================================

    /// <summary>
    /// Loads all DataStores and builds the <see cref="Fdw.Data.Abstractions.IDataStore"/> tree: every
    /// non-gatewayProvider store is composed and built by the connection-agnostic core, then ConfigurationDb's
    /// own gateway-owned stores are merged in.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The assembled IDataStore tree, or the failure of the read that could not be made (FDW-3630): an empty tree says there are no stores, not that they could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<Fdw.Data.Abstractions.IDataStore>>> Load(CancellationToken ct = default)
    {
        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.LoadStarted(_logger);

        var coreResult = await CoreStores(ct).ConfigureAwait(false);
        if (!coreResult.HasSucceeded(out var core) || core is null)
        {
            var reason = coreResult.IsFailure ? coreResult.FailureReason().Message : coreResult.CurrentMessage ?? string.Empty;
            return coreResult.Caused(DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.LoadFailed(_logger, new InvalidOperationException(reason), reason)).WithoutValue().PassUp<IReadOnlyList<Fdw.Data.Abstractions.IDataStore>>();
        }

        var composedStores = core;
        var totalPaths = composedStores.Sum(s => s.Paths.Count);
        var totalContainers = composedStores.Sum(s => s.Paths.Sum(p => p.Containers.Count));

        var result = new List<Fdw.Data.Abstractions.IDataStore>(composedStores);
        var merged = MergeConfigurationGatewayDataStores(result);
        if (!merged.IsSuccess)
            return merged.PassUp<IReadOnlyList<Fdw.Data.Abstractions.IDataStore>>();

        DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.LoadCompleted(_logger, result.Count, totalPaths, totalContainers);
        return Result<IReadOnlyList<IDataStore>>.Succeeded(result);
    }

    // Every configured store, built once for the caller's partition and kept until a table the load read is written, as one store is (FDW-10477).
    // The key carries no store name, and its value type differs from a store's, so it is no store's entry. A load that shows no container is not kept.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<Fdw.Data.Abstractions.IDataStore>>> CoreStores(CancellationToken ct)
        => _gatewayProvider is not null && _gatewayProvider.Get(ConfigurationConnectionName).HasSucceeded(out var gateway) && gateway is IDerivedConfigurationCache derived
            ? derived.Derive(AllStores, () => _coreProvider.Get(ct), stores => stores.Any(HasContainers), ct)
            : _coreProvider.Get(ct);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result MergeConfigurationGatewayDataStores(List<Fdw.Data.Abstractions.IDataStore> result)
    {
        if (_gatewayProvider is null) return Result.Succeeded();

        IReadOnlyList<Fdw.Data.Abstractions.IDataStore> configDbStores;
        try
        {
            var gw = _gatewayProvider.Get(ConfigurationConnectionName);
            if (!gw.HasSucceeded(out var gwValue))
            {
                var reason = gw.IsFailure ? gw.FailureReason().Message : gw.CurrentMessage ?? string.Empty;
                return gw.Caused(DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.LoadFailed(_logger, new InvalidOperationException(reason), reason)).WithoutValue();
            }

            configDbStores = gwValue!.DataStores ?? [];
        }
        catch (Exception ex)
        {
            return Failure.From(DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.LoadFailed(_logger, ex, "ConfigurationDb DataStores read failed"));
        }

        if (configDbStores.Count == 0) return Result.Succeeded();

        var existingNames = new HashSet<string>(
            result.Where(s => !string.IsNullOrWhiteSpace(s.Name)).Select(s => s.Name),
            StringComparer.OrdinalIgnoreCase);
        foreach (var store in configDbStores)
        {
            if (string.IsNullOrWhiteSpace(store.Name)) continue;
            if (existingNames.Contains(store.Name)) continue;
            result.Add(store);
            DataStoreProviderLog<ConfigurationGatewayDataStoreProvider>.DataStoreRegistered(_logger, store.Name, "configuration-gateway");
        }

        return Result.Succeeded();
    }

}
