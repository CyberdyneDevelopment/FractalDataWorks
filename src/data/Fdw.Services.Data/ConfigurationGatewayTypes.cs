using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Collections;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Caching;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Slots;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Data;

/// <summary>
/// Collection of configuration gateway service types — the gateways that read and write
/// configuration itself.
/// </summary>
/// <remarks>
/// Separate from <see cref="DataGatewayServiceTypes"/> because the two answer different questions. A data
/// gateway reaches a DataStore that configuration describes; a configuration gateway reaches the
/// store configuration lives in, and is bound from <c>configurationSchema.json</c> before any row is
/// readable. One collection could carry only one of those.
/// </remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(ConfigurationGatewayTypeBase<IGenericService, IConfigurationGatewayFactory>),
    typeof(IConfigurationGatewayType),
    typeof(ConfigurationGatewayTypes),
    ServiceCategory = "ConfigurationGateway")]
public partial class ConfigurationGatewayTypes : ServiceTypeCollectionBase<
    ConfigurationGatewayTypeBase<IGenericService, IConfigurationGatewayFactory>,
    IConfigurationGatewayType>
{
    /// <summary>
    /// The schema file declaring the connections this app opens before any configuration is readable.
    /// </summary>
    public static string SchemaFileName { get; set; } = "configurationSchema.json";

    /// <summary>
    /// The most keys one statement carries when configuration rows are read by the keys of the rows above them (FDW-4254), and so the
    /// size of the chunks a larger set is read in. Every reader takes it from <see cref="IConfigurationGatewayProvider.KeyChunkSize"/>.
    /// </summary>
    /// <remarks>
    /// This is where the default is declared, and a host changes it at registration, before <c>Register</c> runs; a value below one is
    /// refused there. It is a tuning number: a larger one makes fewer statements for a set of rows, a smaller one carries fewer
    /// parameters in each. It is the number the readers used before it was a setting.
    /// </remarks>
    public static int KeyChunkSize { get; set; } = 1000;

    /// <summary>
    /// How often a host that keeps a result cache looks at the configuration changes the other hosts published, and drops them from
    /// its cache (FDW-4782), when the setting <c>CacheChangePollIntervalSeconds</c> states no number.
    /// </summary>
    /// <remarks>
    /// This is where the default is declared, and a host changes it at registration, before <c>Register</c> runs; a value that is not
    /// positive is refused there. A number the setting states wins. It is a tuning number: a shorter one shows another host's write
    /// sooner, a longer one reads the change tokens less often.
    /// </remarks>
    public static TimeSpan CacheChangePollInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Whether a configuration read that found nothing is kept in the result cache (FDW-9956), when the setting
    /// <c>KeepEmptyConfigurationReads</c> states nothing.
    /// </summary>
    /// <remarks>
    /// This is where the default is declared, and a host changes it at registration, before <c>Register</c> runs. What the setting
    /// states wins. A caller whose session context keeps no empty answer (the MsSql deny principal) keeps none either way.
    /// </remarks>
    public static bool KeepEmptyReads { get; set; } = true;


    /// <summary>
    /// The connection an endpoint's bare, unnamed <see cref="IConfigurationGateway"/> resolves
    /// through: the one the host declared as <c>ConnectionRoles.Platform</c>.
    /// </summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    /// <summary>
    /// Whether configuration changes are published to the other hosts and looked at from them (FDW-4782): only when the platform
    /// store is not the server tier. A host whose platform store is the server tier's file store (such as an MCP host that keeps all
    /// its configuration there) has no store the other hosts' caches read, and that tier is not changed at runtime.
    /// </summary>
    public static bool PublishesCacheChanges
        => !string.Equals(ConfigurationConnection, ServerTierConnectionName, StringComparison.Ordinal);

    /// <summary>
    /// Sets this collection's phases: the schema and the gateways over it, both in Register.
    /// </summary>
    /// <remarks>
    /// One phase and not two because neither body did anything but write to the container, and a
    /// service registration is what Register is for. Nor was there an ordering constraint to
    /// express: <c>Build</c> resolves the schema off the service provider when the gateway is
    /// resolved, not when it is registered, so the schema only has to be in the container before
    /// anything asks for a gateway.
    ///
    /// What that buys is the caller. This domain is the one a host brings up by hand - it needs a
    /// gateway before the collect runs, to read its own server configuration - and bringing it up
    /// is now a single Register call rather than a Configure that must not be forgotten.
    /// </remarks>
    static ConfigurationGatewayTypes()
    {
        var collectOptions = RegisterFunc;

        Registration((builder, loggerFactory) =>
        {
            // A chunk of no keys reads nothing: refused here, where a host sets it, and not found later as a read that never ends.
            if (KeyChunkSize < 1)
            {
                return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayTypes>.KeyChunkSizeInvalid(
                        loggerFactory?.CreateLogger<ConfigurationGatewayTypes>()
                            ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfigurationGatewayTypes>.Instance,
                        KeyChunkSize));
            }

            // An interval of no time looks without pause: refused here, where a host sets it.
            if (CacheChangePollInterval <= TimeSpan.Zero)
            {
                return Failure.From(CacheChangeLog<ConfigurationGatewayTypes>.DeclaredIntervalInvalid(
                        loggerFactory?.CreateLogger<ConfigurationGatewayTypes>()
                            ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfigurationGatewayTypes>.Instance,
                        CacheChangePollInterval));
            }

            var schemaLogger = loggerFactory?.CreateLogger<ConfigurationGatewayTypes>()
                ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfigurationGatewayTypes>.Instance;

            // A placeholder of the schema takes its value from the environment or, on an A/B slot, from the slot file
            // (FDW-5845); one with no value, or two, stops the host with a coded failure.
            var loaded = ConfigurationSchemaLoader.Load(SchemaFileName, schemaLogger);
            if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is not { } schema)
                return loaded.PassUp<IHostApplicationBuilder>();

            builder.Services.TryAddSingleton(schema);

            // The secret managers the schema declares, built now from their declarations and kept out of the container (FDW-6360): the
            // container's provider reads its managers from the configuration store, which nothing built below may touch. A host that
            // declares none gets an empty one, so the connection kinds' providers are given a provider and not null; it answers any name
            // with a coded refusal. Each refusal that follows stops the host: nothing is defaulted and nothing falls back to a bare factory.
            using var factorySnapshot = builder.Services.BuildServiceProvider();
            var declaredSecrets = SchemaSecretManagers.Build(schema, factorySnapshot, schemaLogger);
            if (!declaredSecrets.HasSucceeded(out var declaredSecretsValue) || declaredSecretsValue is not { } schemaSecretManagers)
                return declaredSecrets.PassUp<IHostApplicationBuilder>();

            var connectionSecrets = SchemaSecretManagers.CheckConnections(schema, schemaSecretManagers, schemaLogger);
            if (!connectionSecrets.IsSuccess)
                return connectionSecrets.PassUp<IHostApplicationBuilder>();

            // Every store the host declares, built once from the declaration alone (no connection, secret, file or HTTP is touched), before any gateway
            // exists. A store that does not build stops the host here, with one set of coded messages per store, each carrying the refusal of its own builder:
            // the file names the store, so a host that started without it would be running on a fallback (FDW-6433).
            var declaredStores = ConfigurationGateway.BuildFromSchema(schema, schemaLogger);
            if (!declaredStores.HasSucceeded(out var declaredTree) || declaredTree is null)
                return declaredStores.PassUp<IHostApplicationBuilder>();

            // The host's own declaration of which connection plays which role, recorded now, before anything reads a
            // holder. A host that declares none does not start; nothing here names a connection for it.
            var declared = ConnectionRoleDeclaration.Declare(schema, builder.Environment.ApplicationName, schemaLogger);
            if (!declared.IsSuccess)
                return declared.PassUp<IHostApplicationBuilder>();

            // The purposes the declared connections serve (FDW-10425): one that is listed wrongly stops the host.
            var purposes = ConnectionPurposeDeclaration.Check(schema, builder.Environment.ApplicationName, schemaLogger);
            if (!purposes.IsSuccess)
                return purposes.PassUp<IHostApplicationBuilder>();

            // Whether this copy of the app may do its background work (FDW-5846): a host on an A/B slot reads its role file on
            // every pass; one that is on a slot and cannot say which role it has does not start.
            var role = SlotRole.Create(schemaLogger);
            if (!role.HasSucceeded(out var roleValue) || roleValue is not { } slotRole)
                return role.PassUp<IHostApplicationBuilder>();

            builder.Services.TryAddSingleton(slotRole);

            // What the domain providers fill a row's slot placeholders with, where the row is used (FDW-8433).
            builder.Services.TryAddSingleton<ISlotValues>(sp => new SlotValues(sp.GetService<ILogger<SlotValues>>()));

            var registered = collectOptions(builder, loggerFactory);
            if (!registered.HasSucceeded(out _))
                return registered;

            // The server tier's own cache and its setting, stated here because nothing else can state them.
            // That tier is what every other configuration is read through, this gateway's own cache setting
            // (a row of the data gateway domain) included, so the setting cannot be read from it; and it is
            // built inside this body, before the data gateway domain registers the shared cache.
            // The cache is created privately and handed to that one gateway. It is deliberately NOT
            // registered: Build looks up DataGatewayResultCache for every OTHER tier, and a second
            // registration of that type would replace or shadow the platform tier's cache. It lives as long
            // as the process, like the shared one.
            // Entries expire on the default cache duration (five minutes). ServerConfiguration is not
            // meant to change without a restart, so expiry buys nothing here; keeping entries for the life
            // of the process is a duration chosen where each command is built, not in this body.
            var serverTierCache = new DataGatewayResultCache(new MemoryCache(new MemoryCacheOptions()), loggerFactory);
            var serverTierOptions = new MainDataGatewayConfiguration { IsEnabled = true, EnableCache = true };

            // Tells the other hosts which configuration a write here changed, by a token per tag in the platform store
            // (FDW-4782). Every gateway but the server tier's hands it the tags it changed, whether or not this host keeps
            // a cache, since the other hosts may. Asked for the platform gateway at each flush, not now: the gateways are
            // what take it.
            builder.Services.TryAddSingleton<ICacheChangePublisher>(sp =>
                new CacheChangePublisher(
                    () => sp.GetRequiredService<IConfigurationGatewayProvider>().Get(ConfigurationConnection),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    CacheChangeTokens.Target,
                    sp.GetService<ILogger<CacheChangePublisher>>()));

            // Whether the gateways keep a read that found nothing (FDW-9956): what the setting KeepEmptyConfigurationReads states,
            // read once as the host starts, or KeepEmptyReads declares until then and when it states nothing.
            builder.Services.TryAddSingleton<EmptyReadKeeping>(EmptyReadKeeping.Create);
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, EmptyReadKeeping>(sp => sp.GetRequiredService<EmptyReadKeeping>()));

            builder.Services.TryAddSingleton(sp =>
                new ConfigurationGatewayProvider(
                    connectionName => Build(sp, connectionName, loggerFactory, schemaSecretManagers, serverTierCache, serverTierOptions, (schema, declaredTree)),
                    sp.GetService<ILogger<ConfigurationGatewayProvider>>()));
            builder.Services.TryAddSingleton<IConfigurationGatewayProvider>(sp => sp.GetRequiredService<ConfigurationGatewayProvider>());
            builder.Services.TryAddSingleton<IDatabaseGenerationCatalog>(sp => sp.GetRequiredService<ConfigurationGatewayProvider>());

            // Looks at each configuration database now and then and empties the shared result cache when one was reset or
            // cannot be reached. Takes the cache the gateways take, and how often to look from the setting ResetWatchIntervalSeconds
            // (FDW-3207); a host with no cache or no settings says so and watches nothing.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, DatabaseResetWatcher>(DatabaseResetWatcher.Create));

            // Drops from this host's cache the configuration other hosts changed, from the tokens they publish (FDW-4782).
            // A host with no cache looks at nothing; a host with one looks as often as the setting
            // CacheChangePollIntervalSeconds states, or CacheChangePollInterval declares when it states nothing.
            // One poller: the host starts it, and a caller that was told "not found" by a cached read asks it for a look (FDW-8238).
            builder.Services.TryAddSingleton<CacheChangePoller>(CacheChangePoller.Create);
            builder.Services.TryAddSingleton<ICacheChangeObserver>(sp => sp.GetRequiredService<CacheChangePoller>());
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, CacheChangePoller>(sp => sp.GetRequiredService<CacheChangePoller>()));

            // The declared connections themselves, for platform plumbing that needs one by name -- the credential
            // vault over AuthDb. Same source and factory resolution as the gateways above, so a connection the host
            // declares is reachable without a ConfigurationDb row, and one it does not declare is refused (FDW-1084).
            builder.Services.TryAddSingleton(sp =>
                new DeclaredConnectionProvider(
                    sp.GetRequiredService<ConfigurationSchema>(),
                    sp,
                    schemaSecretManagers,
                    loggerFactory,
                    sp.GetService<ILogger<DeclaredConnectionProvider>>()));
            builder.Services.TryAddSingleton<IDeclaredConnectionProvider>(sp => sp.GetRequiredService<DeclaredConnectionProvider>());
            builder.Services.TryAddSingleton<IDeclaredDocumentRecordConnectionProvider>(sp => sp.GetRequiredService<DeclaredConnectionProvider>());

            // Endpoint bases take IConfigurationGateway directly rather than the provider -- this is
            // the bare, unnamed instance for ConfigurationConnection. Resolved now, from a snapshot,
            // rather than lazily inside a DI factory: a factory delegate has no result to return,
            // only throw, and this codebase fails loud through a result instead. It is the temporary
            // provider's instance: a named lookup on the running host's provider builds its own.
            using var built = builder.Services.BuildServiceProvider();
            var gateways = built.GetRequiredService<IConfigurationGatewayProvider>();

            // Both start-time gateways are built here so that a host whose declarations cannot give one stops now, with its coded refusal.
            // Building one opens nothing, so the order of the two decides only which refusal is reported first. Both belong to this temporary
            // provider: the running host's provider builds its own on the first ask for each connection, and only the platform one below is
            // kept, as the injected IConfigurationGateway.
            var serverGateway = gateways.Get(ServerTierConnectionName);
            if (!serverGateway.HasSucceeded(out var serverGatewayValue) || serverGatewayValue is null)
            {
                var serverLog = loggerFactory?.CreateLogger<ConfigurationGatewayTypes>()
                    ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfigurationGatewayTypes>.Instance;
                var serverUnavailable = ConfigurationGatewayProviderLog<ConfigurationGatewayTypes>.BareGatewayUnavailable(
                    serverLog, ServerTierConnectionName, serverGateway.CurrentMessage ?? string.Empty);
                return serverGateway.IsNone
                    ? Failure.From(serverUnavailable)
                    : serverGateway.Caused(serverUnavailable).WithoutValue().PassUp<IHostApplicationBuilder>();
            }

            var bareGateway = gateways.Get(ConfigurationConnection);
            if (!bareGateway.HasSucceeded(out var bareGatewayValue) || bareGatewayValue is null)
            {
                var log = loggerFactory?.CreateLogger<ConfigurationGatewayTypes>()
                    ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfigurationGatewayTypes>.Instance;
                var bareUnavailable = ConfigurationGatewayProviderLog<ConfigurationGatewayTypes>.BareGatewayUnavailable(
                    log, ConfigurationConnection, bareGateway.CurrentMessage ?? string.Empty);
                return bareGateway.IsNone
                    ? Failure.From(bareUnavailable)
                    : bareGateway.Caused(bareUnavailable).WithoutValue().PassUp<IHostApplicationBuilder>();
            }

            // The container the cache change tokens live in has to be one the host declares: without it no write here
            // reaches the other hosts, and nothing would say so until their caches served old values (FDW-4782).
            var tokenLog = loggerFactory?.CreateLogger<ConfigurationGatewayTypes>()
                ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfigurationGatewayTypes>.Instance;
            var tokenContainer = PublishesCacheChanges
                ? TokenContainerDeclared(bareGatewayValue, tokenLog)
                : Result.Succeeded();
            if (!tokenContainer.IsSuccess)
            {
                return tokenContainer.Caused(CacheChangeLog<ConfigurationGatewayTypes>.TokenContainerNotDeclared(
                        tokenLog,
                        CacheChangeTokens.ContainerName,
                        CacheChangeTokens.PathName,
                        CacheChangeTokens.Target.DataStore,
                        tokenContainer.IsFailure ? tokenContainer.FailureReason().Message : tokenContainer.CurrentMessage ?? string.Empty))
                    .PassUp<IHostApplicationBuilder>();
            }

            builder.Services.TryAddScoped(_ => bareGatewayValue);

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }

    // Whether the platform store declares the token container: the store, its path, then the container.
    [ReturnsResultCodeRange(30000, 39999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result TokenContainerDeclared(IConfigurationGateway gateway, ILogger<ConfigurationGatewayTypes> logger)
    {
        var store = gateway.DataStores.FirstOrDefault(
            s => string.Equals(s.Name, CacheChangeTokens.Target.DataStore, StringComparison.OrdinalIgnoreCase));
        if (store is null)
            return Failure.From(ConfigurationGatewayLog<ConfigurationGatewayTypes>.ResolveContainerStoreNotFound(
                logger, CacheChangeTokens.Target.DataStore, gateway.DataStores.Count, string.Join(", ", gateway.DataStores.Select(s => s.Name))));

        var path = store.Path(CacheChangeTokens.PathName);
        if (!path.HasSucceeded(out var pathValue) || pathValue is null)
            return path.PassUp();

        var container = pathValue.Container(CacheChangeTokens.ContainerName);
        return container.HasSucceeded(out var containerValue) && containerValue is not null ? Result.Succeeded() : container.PassUp();
    }

    /// <summary>The connection this framework's own configuration is read through.</summary>
    private static string ServerTierConnectionName => ServerConnection.Name;

    // Every gateway holds the one tree the registration built (FDW-6433): it says which stores the host declares and nothing of the gateway, and is not changed once built. So the first
    // requests of a host, which ask for a gateway at the same time, build no tree. Only a host that put another schema in the container builds one, from that schema.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Result<IReadOnlyList<IDataStore>> TreeOf<TOwner>(
        ConfigurationSchema schema, (ConfigurationSchema Schema, IReadOnlyList<IDataStore> Stores) registered, ILogger<TOwner> logger) =>
        ReferenceEquals(schema, registered.Schema)
            ? Result<IReadOnlyList<IDataStore>>.Succeeded(registered.Stores)
            : ConfigurationGateway.BuildFromSchema(schema, logger);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<IConfigurationGateway> Build(
        System.IServiceProvider services,
        string connectionName,
        ILoggerFactory? loggerFactory,
        ISecretManagerProvider secretManagers,
        DataGatewayResultCache serverTierCache,
        MainDataGatewayConfiguration serverTierOptions,
        (ConfigurationSchema Schema, IReadOnlyList<IDataStore> Stores) registered)
    {
        var log = loggerFactory?.CreateLogger<ConfigurationGatewayTypes>()
            ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfigurationGatewayTypes>.Instance;

        var schema = services.GetRequiredService<ConfigurationSchema>();
        var declared = schema.Connections.FirstOrDefault(
            c => string.Equals(c.Name, connectionName, StringComparison.OrdinalIgnoreCase));

        if (declared is null)
            return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayTypes>.ConnectionNotDeclared(log, connectionName));

        if (string.IsNullOrWhiteSpace(declared.Implementation))
            return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayTypes>.ConnectionDeclaresNoKind(log, connectionName));

        var connectionType = ConnectionTypes.ByName(declared.Implementation);
        if (ReferenceEquals(connectionType, ConnectionTypes.NotFound))
            return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayTypes>.ConnectionKindNotRegistered(
                    log, connectionName, declared.Implementation));

        // The kind's own provider, built from the kind's factory and the secret managers the schema declares: one path for every host. The
        // factory is resolved from the container, and its registration takes no secret-manager provider. Nothing resolved here may read the
        // configuration store while it is being built: that read comes back to this method, and the host does not finish starting. A service
        // a factory takes that a later registration supplies is an optional dependency, absent while the host is built.
        if (services.GetService(connectionType.FactoryType) is not IConnectionFactory factory)
            return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayTypes>.ConnectionFactoryUnavailable(
                    log, connectionName, connectionType.FactoryType.Name));

        var provider = connectionType.ImplementationProvider(factory, secretManagers, loggerFactory);
        if (!provider.HasSucceeded(out var providerValue) || providerValue is not { } connectionProvider)
            return provider.PassUp<IConfigurationGateway>();

        var declaredTree = TreeOf(schema, registered, log);
        if (!declaredTree.HasSucceeded(out var declaredTreeValue) || declaredTreeValue is not { } declaredStores)
            return declaredTree.PassUp<IConfigurationGateway>();

        var emptyReads = services.GetRequiredService<EmptyReadKeeping>();

        return Result<IConfigurationGateway>.Succeeded(
            new ConfigurationGateway(
                connectionName,
                connectionProvider,
                schema,
                services.GetService<ILogger<ConfigurationGateway>>(),
                // Why conditional: the gateway onto the server tier is what the configuration is read
                // through, so asking for that configuration while building it would recurse. It is given the
                // cache and setting the Registration body states for it; every other tier reads its setting
                // from the configuration, and shares the cache the data gateway domain registers.
                string.Equals(connectionName, ServerTierConnectionName, System.StringComparison.Ordinal)
                    ? serverTierCache
                    : services.GetService<DataGatewayResultCache>(),
                string.Equals(connectionName, ServerTierConnectionName, System.StringComparison.Ordinal)
                    ? serverTierOptions
                    : services.GetService<MainDataGatewayConfiguration>(),
                services.GetService<IAuthenticationContextAccessor>(),
                // The server tier is a file store no other host caches, and is not changed at runtime: it publishes nothing,
                // and nothing is published at all when the platform store is that tier (there is no token container to write).
                string.Equals(connectionName, ServerTierConnectionName, System.StringComparison.Ordinal) || !PublishesCacheChanges
                    ? null
                    : services.GetService<ICacheChangePublisher>(),
                () => emptyReads.Keeps,
                declaredStores));
    }


}
