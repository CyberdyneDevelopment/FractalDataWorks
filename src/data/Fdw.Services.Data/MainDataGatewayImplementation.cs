using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Collections;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Abstractions.DataConfigurationRules;
using Fdw.Services.Data.Abstractions.DataOptionRows;
using Fdw.Services.Data.DataConfigurationRules;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Data.DataOptionRows;
using Fdw.Services.Data.Abstractions.ColumnValues;
using Fdw.Services.Data.ColumnValues;
using Fdw.Services.Data.Limits;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Data.Logging;

using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Commands;
using Fdw.Services.Data.Promotions;
using Fdw.Configuration;

namespace Fdw.Services.Data;

/// <summary>
/// The data gateway implementation this framework ships. Registers <see cref="IDataGateway"/>,
/// <see cref="IDataStoreProvider"/>, and <see cref="ISchemaInformationService"/>
/// with the dependency injection container.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(DataGatewayServiceTypes), "Main")]
public sealed class MainDataGatewayImplementation : DataGatewayTypeBase<IGenericService, IDataGatewayFactory>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MainDataGatewayImplementation"/> class.
    /// </summary>
    public MainDataGatewayImplementation()
        : base(
            DataGatewayNames.Main,
            "DataGateway:Main",
            "Main DataGateway",
            "The data gateway this framework ships, with DataStoreProvider, SchemaInformation and DataSetResolver", defaultPathName: "dg", defaultContainerName: "MainDataGatewayConfiguration")
    {
        ColumnValuesDefaultTake = 12;
        ColumnValuesMaximumTake = 200;

        // Initialize, because both providers have to be resolvable: the option is the only thing
        // that knows which implementation it is, and the domain provider dispatches by the name
        // registered here. Without it the domain record names a kind the registry never heard of.
        Initialization((host, loggerFactory) =>
        {
            var attached = host.Services.GetRequiredService<IDataGatewayConfigurationProvider>()
                .Register(Name, host.Services.GetRequiredService<IMainDataGatewayConfigurationProvider>());
            if (!attached.IsSuccess)
                return attached.PassUp<IHost>();

            return Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            builder.Services.AddSingleton<IMainDataGatewayConfigurationProvider, MainDataGatewayConfigurationProvider>(sp => new MainDataGatewayConfigurationProvider(sp.GetRequiredService<ILogger<MainDataGatewayConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), DataGatewayServiceTypes.ConfigurationConnection, PathName, Container));


            // Why the domain provider and not the implementation one: the domain record says which
            // implementation this host runs, and routing to it is the domain provider's job. Reading
            // the implementation directly would name one in code and make the record decorative.
            //
            // Why resolved eagerly here rather than lazily inside a DI factory: a factory delegate has
            // no Result channel back to the platform, only throw -- which this codebase doesn't
            // do. Reading it now, from a snapshot of what's registered so far (same pattern as
            // SerilogLoggingType/OpenTelemetryType), lets a bad row fail loud through the ordinary
            // Register-phase Result instead.
            using var built = builder.Services.BuildServiceProvider();

            var domainProvider = built.GetRequiredService<IDataGatewayConfigurationProvider>();

            // The domain compose needs "Main" registered against ITS OWN instance of the domain
            // provider before it can dispatch to it -- Initialization does the same call against the
            // real host later, for the real request-serving container. This one only lives as long
            // as `built`.
            var attached = domainProvider.Register(Name, built.GetRequiredService<IMainDataGatewayConfigurationProvider>());
            if (!attached.IsSuccess)
                return attached.PassUp<IHostApplicationBuilder>();

            // The elevation is opened and closed around this read. Note this one is in the REGISTER
            // phase, before Build() -- a host that brackets only its post-Build Initialize calls never
            // covered this read at all. The accessor resolved from `built` is a different instance
            // than the running host's, which does not matter: AuthenticationContextAccessor's backing
            // AsyncLocal is static, so every instance reads and writes the one ambient slot.
            Result<IDataGatewayImplementationConfiguration> result;
            using (new SystemAuthenticationContextScope(
                built.GetRequiredService<IAuthenticationContextAccessor>()))
            {
#pragma warning disable VSTHRD002
                result = domainProvider.Get("DataGateway").GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
            }

            if (!result.HasSucceeded(out var resultValue) || resultValue is null)
            {
                return result.PassUp<IHostApplicationBuilder>();
            }

            // The domain provider hands back the implementation the DataGateway row names.
            if (resultValue is not MainDataGatewayConfiguration configuration)
            {
                var log = loggerFactory?.CreateLogger<MainDataGatewayImplementation>()
                    ?? NullLogger<MainDataGatewayImplementation>.Instance;
                return Failure.From(DataGatewayProviderLog<MainDataGatewayImplementation>.ConfigurationTypeMismatch(
                        log, resultValue.GetType().Name));
            }

            builder.Services.AddSingleton(configuration);


            builder.Services.TryAddScoped<ISchemaInformationService, SchemaInformationService>();

            // FDW-3617: DDL run on a connection by its name, through the connection type's own capability.
            builder.Services.TryAddScoped<ISchemaDdlService, SchemaDdlService>();

            // FDW-5664: the option rows of a container, in the options table the server settings name, read and written through this gateway.
            builder.Services.TryAddScoped<IDataOptionRows, DataOptionRowService>();
            DataOptionRowsLog<DataOptionRowService>.Registered(loggerFactory?.CreateLogger<DataOptionRowService>() ?? NullLogger<DataOptionRowService>.Instance);

            // FDW-6345: the data configuration rules and their values, in the tables the settings name, beside the option rows above.
            builder.Services.TryAddScoped<IDataConfigurationRules, DataConfigurationRuleService>();
            builder.Services.TryAddScoped<IDataConfigurationRuleNames, DataConfigurationRuleNames>();
            DataOptionRulesLog<DataConfigurationRuleService>.Registered(loggerFactory?.CreateLogger<DataConfigurationRuleService>() ?? NullLogger<DataConfigurationRuleService>.Instance);

            // FDW-8785: the owner a create or an update of a data set states is judged before anything is written. Scoped: it reads the caller and the workspace access policy.
            builder.Services.TryAddScoped<IDataSetOwnerChecks, DataSetOwnerService>();
            builder.Services.TryAddScoped<DataSetOwnerService>();

            // FDW-8978: what a workspace note about a data set calls its subject. Added beside the workspace's own source, never in place of it.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkspaceSubjectLabelSource, DataSetSubjectLabelSource>(
                sp => new DataSetSubjectLabelSource(() => sp.GetRequiredService<IDataSetConfigurationProvider>(), sp.GetService<ILogger<DataSetSubjectLabelSource>>())));
            DataSetSubjectLabelLog<DataSetSubjectLabelSource>.Registered(loggerFactory?.CreateLogger<DataSetSubjectLabelSource>() ?? NullLogger<DataSetSubjectLabelSource>.Instance);

            // FDW-9321: what a workspace resource or note about a data store or a data view calls its subject. The workspace attach route asks the label service for every kind, so an owner that
            // states no label leaves its kind unattachable; these two are this package's to state.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkspaceSubjectLabelSource, DataStoreSubjectLabelSource>(
                sp => new DataStoreSubjectLabelSource(() => sp.GetRequiredService<IDataStoreConfigurationProvider>(), sp.GetService<ILogger<DataStoreSubjectLabelSource>>())));
            DataSetSubjectLabelLog<DataStoreSubjectLabelSource>.DataStoreRegistered(loggerFactory?.CreateLogger<DataStoreSubjectLabelSource>() ?? NullLogger<DataStoreSubjectLabelSource>.Instance);
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkspaceSubjectLabelSource, DataViewSubjectLabelSource>(
                sp => new DataViewSubjectLabelSource(() => sp.GetRequiredService<IDataSetVariationConfigurationProvider>(), sp.GetService<ILogger<DataViewSubjectLabelSource>>())));
            DataSetSubjectLabelLog<DataViewSubjectLabelSource>.DataViewRegistered(loggerFactory?.CreateLogger<DataViewSubjectLabelSource>() ?? NullLogger<DataViewSubjectLabelSource>.Instance);
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkspaceSubjectLabelSource, ConnectionSubjectLabelSource>(
                sp => new ConnectionSubjectLabelSource(() => sp.GetRequiredService<ConnectionConfigurationProvider>(), sp.GetService<ILogger<ConnectionSubjectLabelSource>>())));
            DataSetSubjectLabelLog<ConnectionSubjectLabelSource>.ConnectionRegistered(loggerFactory?.CreateLogger<ConnectionSubjectLabelSource>() ?? NullLogger<ConnectionSubjectLabelSource>.Instance);

            // FDW-6967: the owner of a path or a container of a shared store, and whose scope decides a write of one. Scoped: it reads the caller.
            builder.Services.TryAddScoped<IDataStoreItemOwnership, DataStoreItemOwnership>();
            // FDW-6968: the one way to change or delete a data store that exists, each path and container decided at its owner's scope or the store's.
            // FDW-7990: a write past an owner that is to be recorded is recorded in the administrative audit before it is made.
            builder.Services.TryAddScoped<IDataStoreWrites>(sp => new DataStoreWrites(
                sp.GetRequiredService<DataStoreConfigurationProvider>(),
                sp.GetRequiredService<IDataStoreItemOwnership>(),
                new DataStoreRecordedWriteAudit(sp.GetRequiredService<IAdministrativeAudit>(), sp.GetService<ILogger<DataStoreWrites>>()?.ForOwner<DataStoreRecordedWriteAudit>()),
                sp.GetService<ILogger<DataStoreWrites>>()));
            // FDW-8482: what a pipeline run writes in an owned path or container is decided at the same scope, and recorded the same way, before the run is admitted.
            builder.Services.TryAddScoped<IDataStoreRunWrites>(sp => new DataStoreRunWrites(
                sp.GetRequiredService<IDataStoreConfigurationProvider>(),
                sp.GetRequiredService<IDataStoreItemOwnership>(),
                new DataStoreRecordedWriteAudit(sp.GetRequiredService<IAdministrativeAudit>(), sp.GetService<ILogger<DataStoreRunWrites>>()?.ForOwner<DataStoreRecordedWriteAudit>()),
                sp.GetRequiredService<IAuthenticationContextAccessor>(),
                sp.GetService<ILogger<DataStoreRunWrites>>()));
            // FDW-8121: a detach, a close or a delete of a workspace that releases a path or container it owns passes the same decision as a write of
            // it. Add, not TryAdd: it replaces the workspaces package's gate, which refuses what nobody decides.
            builder.Services.AddScoped<IWorkspaceOwnedItemGate>(sp => new DataStoreOwnedItemGate(
                sp.GetRequiredService<IDataStoreConfigurationProvider>(),
                sp.GetRequiredService<IDataStoreItemOwnership>(),
                new DataStoreRecordedWriteAudit(sp.GetRequiredService<IAdministrativeAudit>(), sp.GetService<ILogger<DataStoreOwnedItemGate>>()?.ForOwner<DataStoreRecordedWriteAudit>()),
                sp.GetRequiredService<IAuthenticationContextAccessor>(),
                sp.GetService<ILogger<DataStoreOwnedItemGate>>()));
            // FDW-8982: how a promotion moves a data set and a data store from one workspace to another. Each is a seam this package owns the kinds of; the promotion finds the
            // mover of an item by its kind. Scoped: they read as the caller.
            builder.Services.AddScoped<IWorkspaceResourceMover>(sp => new DataSetPromotionMover(
                sp.GetRequiredService<DataSetConfigurationProvider>(),
                sp.GetRequiredService<IDataStoreConfigurationProvider>(),
                sp.GetRequiredService<IAuthenticationContextAccessor>(),
                sp.GetService<ILogger<DataSetPromotionMover>>()));
            builder.Services.AddScoped<IWorkspaceResourceMover>(sp => new DataStorePromotionMover(
                sp.GetRequiredService<DataStoreConfigurationProvider>(),
                sp.GetService<ILogger<DataStorePromotionMover>>()));
            // FDW-8983: a path and a container are moved by one mover, registered once for each kind.
            builder.Services.AddScoped(sp => ItemLocator(sp));
            builder.Services.AddScoped<IWorkspaceResourceMover>(sp => ItemMover(
                DataPathItemType.KindName, sp.GetRequiredService<DataStoreItemLocator>().FindPath, DataStoreItemLocation.ReachedByPath, sp));
            builder.Services.AddScoped<IWorkspaceResourceMover>(sp => ItemMover(
                DataContainerItemType.KindName, sp.GetRequiredService<DataStoreItemLocator>().FindContainer, DataStoreItemLocation.ReachedByContainer, sp));
            DataStoreItemOwnershipLog<DataStoreItemOwnership>.Registered(loggerFactory?.CreateLogger<DataStoreItemOwnership>() ?? NullLogger<DataStoreItemOwnership>.Instance);

            // FDW-5666: the column values search reads containers through this gateway, with the page sizes this option declares.
            var columnValuesLog = loggerFactory?.CreateLogger<ContainerColumnValues>() ?? NullLogger<ContainerColumnValues>.Instance;
            var columnValuesPaging = new ColumnValuesPaging(ColumnValuesDefaultTake, ColumnValuesMaximumTake);
            if (!columnValuesPaging.IsUsable)
                return Failure.From(ColumnValuesLog<ContainerColumnValues>.PagingSettingsInvalid(columnValuesLog, ColumnValuesDefaultTake, ColumnValuesMaximumTake));

            builder.Services.TryAddSingleton(columnValuesPaging);
            builder.Services.TryAddScoped<IContainerColumnValues, ContainerColumnValues>();
            ColumnValuesLog<ContainerColumnValues>.Registered(columnValuesLog, ColumnValuesDefaultTake, ColumnValuesMaximumTake);

            builder.Services.AddMemoryCache();

            builder.Services.TryAddSingleton<DataGatewayResultCache>();
            builder.Services.AddSingleton<ICacheInvalidator>(sp => sp.GetRequiredService<DataGatewayResultCache>());

            builder.Services.TryAddSingleton<IConnectionLimitResolver, PassThroughConnectionLimitResolver>();
            builder.Services.TryAddSingleton<ConnectionLimitCounterStore>();

            // Why a factory and not a scoped IDataGateway registration: Create() builds a brand new
            // gateway on every call, so nothing here is ever captured across a scope boundary. The
            // factory is singleton -- it holds only the other singleton-safe pieces a gateway is
            // built from -- and MainDataGatewayProvider, also singleton, simply calls it on every ask.
            builder.Services.TryAddSingleton<IDataGatewayFactory, DataGatewayFactory>();

            builder.Services.TryAddSingleton<IDataGatewayProvider, MainDataGatewayProvider>();

            builder.Services.AddHostedService(sp =>
                new DailyLimitResetJob(
                    sp.GetRequiredService<ConnectionLimitCounterStore>(),
                    sp.GetService<ILoggerFactory>()));

            return Result<IHostApplicationBuilder>.Succeeded(builder);
    
        });

    }

    /// <summary>
    /// Gets or sets the number of values a column values search answers when the request states none (FDW-5666). Declared here as
    /// this option's own value; a host may change it at registration.
    /// </summary>
    public int ColumnValuesDefaultTake { get; set; }

    /// <summary>
    /// Gets or sets the most values one column values page may hold (FDW-5666); a request above it is refused, never cut. Declared
    /// here as this option's own value; a host may change it at registration.
    /// </summary>
    public int ColumnValuesMaximumTake { get; set; }

    // The locator of the items of a shared data store (FDW-8983), one for each scope so every mover of a promotion shares its one read of the stores: it reads every data store
    // whole, as the caller.
    private static DataStoreItemLocator ItemLocator(IServiceProvider services)
    {
        var stores = services.GetRequiredService<DataStoreConfigurationProvider>();
        return new DataStoreItemLocator(token => stores.Get(
            Fdw.Services.Abstractions.ConfigurationLevels.WholeAggregate, Fdw.Services.Abstractions.ConfigurationReadOptions.WithoutFilledMembers, token));
    }

    // The mover of one kind of item of a shared data store (FDW-8983): it writes the owning link through the data store provider's placement.
    private static DataStoreItemPromotionMover ItemMover(
        string kindName,
        Func<Guid, System.Threading.CancellationToken, System.Threading.Tasks.Task<Result<DataStoreItemLocation?>>> find,
        Func<DataStoreItemLocation, Fdw.Services.Workspaces.Promotions.PromotionDependency> reaches,
        IServiceProvider services) =>
        new(
            kindName,
            find,
            reaches,
            services.GetRequiredService<DataStoreConfigurationProvider>().Placement,
            services.GetRequiredService<IDataStoreItemOwnership>(),
            services.GetService<ILogger<DataStoreItemPromotionMover>>());
}
