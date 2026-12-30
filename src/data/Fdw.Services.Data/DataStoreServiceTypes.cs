using Fdw.Configuration;
﻿using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Collections;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Fdw.Services.Connections.Commands;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Data.Commands;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Search;
using Fdw.Data.Transformations.Configuration;
using Fdw.Services.Data.Transformations;

namespace Fdw.Services.Data;

/// <summary>
/// Collection of datastore service types — the services that serve what configuration describes.
/// </summary>
/// <remarks>
/// Datastores and datasets are described by configuration rather than chosen from a set of kinds, so
/// this collection has one option. It exists to own the registrations: the configuration providers for
/// both, and the two services that read them and hand what they read to a builder.
/// </remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(DataStoreServiceTypeBase<IGenericService, IServiceFactory<IGenericService, IServiceConfiguration>>),
    typeof(IDataStoreServiceType),
    typeof(DataStoreServiceTypes),
    ServiceCategory = "DataStoreService")]
public partial class DataStoreServiceTypes : ServiceTypeCollectionBase<
    DataStoreServiceTypeBase<IGenericService, IServiceFactory<IGenericService, IServiceConfiguration>>,
    IDataStoreServiceType>
{
    /// <summary>
    /// The connection this domain's configuration rows are read from and written to.
    /// </summary>
    public static string ConfigurationConnection => DataStoreTypes.ConfigurationConnection;

    // The tables whose lists search descriptions in their own query, each checked at start (FDW-8143, FDW-8144, FDW-8146).
    private static readonly string[] SearchedTables = ["DataSet", "DataStore", "DataContainer", "DataSetVariationList", "Transformation", "Category"];

    /// <summary>
    /// Sets this collection's Register body: the option collect, then the configuration providers and
    /// the services over them.
    /// </summary>
    static DataStoreServiceTypes()
    {
        // The domain providers this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<DataStoreConfigurationProvider>();
        AttachesAtStart<DataSetConfigurationProvider>();
        AttachesAtStart<DataSetVariationListProvider>();
        AttachesAtStart<CategoryConfigurationProvider>();
        AttachesAtStart<TransformationConfigurationProvider>();

        var collectOptions = RegisterFunc;
        var initializeOptions = InitializationFunc;

        // The data store provider is built on the cross-tenant change policy, which the Settings service type registers (FDW-4459); checked once at Initialize, after every registration.
        Requires<Fdw.Services.Multitenancy.Abstractions.ICrossTenantChangePolicy>(DataStoreCrossTenantLog<ServiceRequirement>.CrossTenantChangePolicyNotRegistered);

        // The data set (FDW-6121), data store (FDW-6208), category (FDW-6815) and transformation (FDW-6208) providers write each description with the descriptions writer, in the unit of the write: a host that
        // registered this collection without the Descriptions service type is refused here with a coded message, never given a provider that fails on its first save.
        Requires<Fdw.Services.Descriptions.IDescriptionWriter>(DataSetDescriptionsRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        // The implementation providers are attached to their domain providers after Build, once the options have initialized, so a registration that fails stops the host with
        // a failed result and does not throw out of a singleton factory or pass unseen (FDW-3966).
        Initialization((host, loggerFactory) =>
        {
            var initialized = initializeOptions(host, loggerFactory);
            if (!initialized.HasSucceeded(out _))
            {
                return initialized;
            }

            var attached = DataDomainRegistrations.Attach(host.Services);
            if (!attached.IsSuccess)
            {
                return attached.PassUp<IHost>();
            }

            // The data set, data store, container, data view and transformation lists search the descriptions and read each thing's own in their one query
            // (FDW-8143, FDW-8144, FDW-8146): a store that holds one of their tables and declares no descriptions is refused here, not at the first list.
            var descriptions = host.Services.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>();
            foreach (var table in SearchedTables)
            {
                var declared = descriptions.DeclaredBeside(ConfigurationConnection, table);
                if (!declared.IsSuccess)
                {
                    return declared.PassUp<IHost>();
                }
            }

            return Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            var registered = collectOptions(builder, loggerFactory);
            if (!registered.HasSucceeded(out _))
                return registered;

            // Why here: the collection owns what there is one of per domain. A provider that
            // registers itself is a second place to look and a second thing to keep in step.
            // Why every option: DataStore has one implementation table, so one implementation provider
            // serves every kind, and the kinds are whichever options attached -- including ones declared
            // outside FDW. DataSet is not like that any more: its three kinds are three implementations.
            builder.Services.TryAddSingleton<DataStoreImplementationConfigurationProvider>(sp =>
                new DataStoreImplementationConfigurationProvider(
                    sp.GetRequiredService<ILogger<DataStoreImplementationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "DataStoreConfiguration"));
            builder.Services.TryAddSingleton<IImplementationConfigurationProvider<IDataStoreImplementationConfiguration>>(
                sp => sp.GetRequiredService<DataStoreImplementationConfigurationProvider>());
            // The connection a store names is checked by citation, not by a foreign key (FDW-8397): the connection domain registers itself as a cited domain.
            builder.Services.TryAddSingleton<ICitedConfigurations, CitedConfigurations>();
            builder.Services.TryAddSingleton<DataStoreConfigurationProvider>(sp =>
            {
                var domain = new DataStoreConfigurationProvider(
                    sp.GetRequiredService<ILogger<DataStoreConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "DataStore",
                    ConfigurationPlacementSource.From(sp),
                    sp.GetRequiredService<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(),
                    sp.GetRequiredService<Fdw.Services.Multitenancy.Abstractions.ICrossTenantChangePolicy>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionWriter>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>(),
                    new Lazy<ICitedConfigurations>(() => sp.GetRequiredService<ICitedConfigurations>()),
                    new Lazy<IConnectionPurposeGate>(() => sp.GetRequiredService<IConnectionPurposeGate>()));
                return domain;
            });
            builder.Services.TryAddSingleton<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>(
                sp => sp.GetRequiredService<DataStoreConfigurationProvider>());
            builder.Services.TryAddSingleton<IDataStoreConfigurationProvider>(
                sp => sp.GetRequiredService<DataStoreConfigurationProvider>());
            // A cited domain (FDW-8979): a document link names a data store's durable id, and the link target check asks this provider whether it is current. One line per cited
            // domain, in the two-type form TryAddEnumerable needs; the factory hands out the one provider instance the rest of the host reads through.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IDomainConfigurationProvider, DataStoreConfigurationProvider>(sp => sp.GetRequiredService<DataStoreConfigurationProvider>()));
            // The paths and containers of a store are children, not domains, so a link to one is answered by the store provider itself (FDW-8979). It is a second source beside the
            // cited one; a kind both claim is refused at Initialize.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<Fdw.Documents.Records.Abstractions.Links.ILinkTargetSource, DataStoreItemLinkTargetSource>(sp =>
                new DataStoreItemLinkTargetSource(sp.GetRequiredService<IDataStoreConfigurationProvider>(), sp.GetService<ILogger<DataStoreItemLinkTargetSource>>())));

            // Each kind of data set is its own implementation with its own table and provider (FDW-1031); the
            // domain row says which kind a data set is, and the domain provider reads that kind's table.
            builder.Services.TryAddSingleton<SimpleDataSetConfigurationProvider>(sp =>
                new SimpleDataSetConfigurationProvider(
                    sp.GetRequiredService<ILogger<SimpleDataSetConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "SimpleDataSetConfiguration"));
            builder.Services.TryAddSingleton<CompoundDataSetConfigurationProvider>(sp =>
                new CompoundDataSetConfigurationProvider(
                    sp.GetRequiredService<ILogger<CompoundDataSetConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "CompoundDataSetConfiguration"));
            builder.Services.TryAddSingleton<FederatedDataSetConfigurationProvider>(sp =>
                new FederatedDataSetConfigurationProvider(
                    sp.GetRequiredService<ILogger<FederatedDataSetConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "FederatedDataSetConfiguration"));
            builder.Services.TryAddSingleton<VariationDataSetConfigurationProvider>(sp =>
                new VariationDataSetConfigurationProvider(
                    sp.GetRequiredService<ILogger<VariationDataSetConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "VariationDataSetConfiguration"));
            builder.Services.TryAddSingleton<GraphDataSetConfigurationProvider>(sp =>
                new GraphDataSetConfigurationProvider(
                    sp.GetRequiredService<ILogger<GraphDataSetConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "GraphDataSetConfiguration"));
            builder.Services.TryAddSingleton<DataSetConfigurationProvider>(sp =>
            {
                var domain = new DataSetConfigurationProvider(
                    sp.GetRequiredService<ILogger<DataSetConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "DataSet",
                    ConfigurationPlacementSource.From(sp),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionWriter>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>(),
                    sp.GetRequiredService<ITransformationAttachmentProvider>(),
                    new Lazy<IDataStoreConfigurationProvider>(() => sp.GetRequiredService<IDataStoreConfigurationProvider>()), ConfigurationAppLinksSource.From(sp));
                return domain;
            });
            builder.Services.TryAddSingleton<IDomainConfigurationProvider<IDataSetImplementationConfiguration>>(
                sp => sp.GetRequiredService<IDataSetConfigurationProvider>());

            // A variation is a view of a data set, and a data set of kind Variation (FDW-3638): it is stored in data.DataSet and read
            // and written through the data set provider above, with the kinds before it. The variation provider narrows that to the
            // variations, and reads the lists of them from the data.DataSetVariationList view.
            builder.Services.TryAddSingleton<DataSetVariationListProvider>(sp =>
                new DataSetVariationListProvider(
                    sp.GetRequiredService<ILogger<DataSetVariationListProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "data", "DataSetVariationList",
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>()));
            builder.Services.TryAddSingleton<DataSetVariationConfigurationProvider>(sp =>
                new DataSetVariationConfigurationProvider(
                    sp.GetRequiredService<IDataSetConfigurationProvider>(),
                    sp.GetRequiredService<DataSetVariationListProvider>(),
                    sp.GetService<ILogger<DataSetVariationConfigurationProvider>>()));
            builder.Services.TryAddSingleton<IDataSetVariationConfigurationProvider>(
                sp => sp.GetRequiredService<DataSetVariationConfigurationProvider>());

            // A name that is a data set or a variation of one, resolved in one place for every route that only reads (FDW-2390).
            builder.Services.TryAddSingleton<IDataSetResolver>(sp =>
                new DataSetResolver(
                    sp.GetRequiredService<IDataSetConfigurationProvider>(),
                    sp.GetRequiredService<IDataSetVariationConfigurationProvider>(),
                    sp.GetService<ILogger<DataSetResolver>>()));

            // Who owns a variation and so may be told what it varies (FDW-5446). Scoped: it reads the caller. The workspace package registers one that also answers for a
            // Scoped variation, in its place.
            builder.Services.TryAddScoped<IVariationChainAccess>(sp =>
                new DataViewChainAccess(sp.GetRequiredService<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>()));

            // The status of the data sets the caller may see (FDW-4488). Scoped: the tenant, the pipelines that write the data sets and their latest runs are the caller's. The pipelines
            // implement IDataSetWriterRuns, so a host that serves the status also runs them; a host that does not fails when a request asks for it.
            builder.Services.TryAddScoped<IDataSetStatuses>(sp =>
                new DataSetStatusProvider(
                    sp.GetRequiredService<IDataSetConfigurationProvider>(),
                    sp.GetRequiredService<IDataSetWriterRuns>(),
                    sp.GetRequiredService<Fdw.Services.Settings.IEffectiveSettingsProvider>(),
                    sp.GetRequiredService<Fdw.Services.Multitenancy.Abstractions.ITenantContext>(),
                    sp.GetRequiredService<System.TimeProvider>(),
                    sp.GetService<ILogger<DataSetStatusProvider>>()));

            // The rows of a data set for a consumer that is not a data query, such as a calculation's input (FDW-3130): read through
            // the gateway the consumer holds, so the access is the caller's, and capped.
            builder.Services.TryAddSingleton<IDataSetRowReader>(sp =>
                new DataSetRowReader(
                    sp.GetRequiredService<IDataSetResolver>(),
                    sp.GetService<ILogger<DataSetRowReader>>(),
                    sp.GetService<IFilterCalculations>()));

            // A category is one node of a category tree (FDW-1270, FDW-1465): its own domain whose implementation is its
            // type, DataSet, Glossary or Custom. Each type's table holds only the key; the fields of a node live on the domain row, so
            // the whole tree reads in one query.
            builder.Services.TryAddSingleton<DataSetCategoryConfigurationProvider>(sp =>
                new DataSetCategoryConfigurationProvider(
                    sp.GetRequiredService<ILogger<DataSetCategoryConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "catalog", "DataSetCategoryConfiguration"));
            builder.Services.TryAddSingleton<CustomCategoryConfigurationProvider>(sp =>
                new CustomCategoryConfigurationProvider(
                    sp.GetRequiredService<ILogger<CustomCategoryConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "catalog", "CustomCategoryConfiguration"));
            builder.Services.TryAddSingleton<GlossaryCategoryConfigurationProvider>(sp =>
                new GlossaryCategoryConfigurationProvider(
                    sp.GetRequiredService<ILogger<GlossaryCategoryConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "catalog", "GlossaryCategoryConfiguration"));
            builder.Services.TryAddSingleton<CategoryConfigurationProvider>(sp =>
            {
                var domain = new CategoryConfigurationProvider(
                    sp.GetRequiredService<ILogger<CategoryConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "catalog", "Category",
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionWriter>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>());
                return domain;
            });
            builder.Services.TryAddSingleton<ICategoryConfigurationProvider>(
                sp => sp.GetRequiredService<CategoryConfigurationProvider>());
            builder.Services.TryAddSingleton<IDomainConfigurationProvider<ICategoryImplementationConfiguration>>(
                sp => sp.GetRequiredService<ICategoryConfigurationProvider>());

            // A transformation is defined once and used later (FDW-846, FDW-962). Field transforms one
            // column and is attached to field mappings; Map, Filter, Calculate, Aggregate and Lookup
            // transform whole inputs and run in pipeline stages. Each is an implementation of the one
            // Transformation domain, and each implementation's child rows hang off its own row.
            builder.Services.TryAddSingleton<FieldTransformationConfigurationProvider>(sp =>
                new FieldTransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<FieldTransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "FieldTransformationConfiguration"));
            builder.Services.TryAddSingleton<MapTransformationConfigurationProvider>(sp =>
                new MapTransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<MapTransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "MapTransformationConfiguration"));
            builder.Services.TryAddSingleton<FilterTransformationConfigurationProvider>(sp =>
                new FilterTransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<FilterTransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "FilterTransformationConfiguration"));
            builder.Services.TryAddSingleton<CalculateTransformationConfigurationProvider>(sp =>
                new CalculateTransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<CalculateTransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "CalculateTransformationConfiguration"));
            builder.Services.TryAddSingleton<BuiltTransformationConfigurationProvider>(sp =>
                new BuiltTransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<BuiltTransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "BuiltTransformationConfiguration"));
            builder.Services.TryAddSingleton<AggregateTransformationConfigurationProvider>(sp =>
                new AggregateTransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<AggregateTransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "AggregateTransformationConfiguration"));
            builder.Services.TryAddSingleton<LookupTransformationConfigurationProvider>(sp =>
                new LookupTransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<LookupTransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "LookupTransformationConfiguration"));
            builder.Services.TryAddSingleton<TransformationConfigurationProvider>(sp =>
            {
                var domain = new TransformationConfigurationProvider(
                    sp.GetRequiredService<ILogger<TransformationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    DataStoreTypes.ConfigurationConnection, "transform", "Transformation",
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionWriter>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>(),
                    RunContentSaveGateSource.From(sp));
                return domain;
            });
            builder.Services.TryAddSingleton<ITransformationConfigurationProvider>(
                sp => sp.GetRequiredService<TransformationConfigurationProvider>());
            builder.Services.TryAddSingleton<ITransformationAttachmentProvider>(
                sp => sp.GetRequiredService<TransformationConfigurationProvider>());

            // The searches for the fields of data sets and of containers: one service of the interface per kind, taken together as the
            // sources a catalog search asks (FDW-2444).
            builder.Services.AddSingleton<IRankedSearch>(sp => new DataSetFieldSearch(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), DataStoreTypes.ConfigurationConnection, "data",
                new DataSetFieldDescriptions(
                    sp.GetRequiredService<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(), sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>()),
                sp.GetRequiredService<ILogger<DataSetFieldSearch>>()));
            builder.Services.AddSingleton<IRankedSearch>(sp => new ContainerFieldSearch(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), DataStoreTypes.ConfigurationConnection, "data",
                new ContainerFieldDescriptions(
                    sp.GetRequiredService<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(), sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>()),
                sp.GetRequiredService<ILogger<ContainerFieldSearch>>()));

            // The containers of all stores, one page at a time, with the names of their paths and stores (FDW-2311).
            builder.Services.AddSingleton<IDataStoreContainerPages>(sp => new DataStoreContainerPages(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), DataStoreTypes.ConfigurationConnection, "data",
                sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>(),
                sp.GetRequiredService<ILogger<DataStoreContainerPages>>()));

            // What makes an attached transformation apply on a data-set read (FDW-877).
            builder.Services.TryAddSingleton<FieldMappingTransformationResolver>();

            // The strategy a Federated or Graph data set that states none reads under (FDW-6806) and each strategy's values (FDW-6901), through the
            // one declared-defaults mechanism: what the host's configuration states under DataStores:Federation wins, else a host's
            // ServiceTypeDefaults.Override, else what the Federated kind and each strategy declare. A value that cannot be used refuses
            // registration. A host that registers its own FederationSettings first replaces them.
            var federation = FederationSettingsConfiguration.Read(
                builder, (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<FederationSettings>());
            if (!federation.HasSucceeded(out var federationValue) || federationValue is null)
                return federation.PassUp<IHostApplicationBuilder>();
            builder.Services.TryAddSingleton(federationValue);

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }
}
