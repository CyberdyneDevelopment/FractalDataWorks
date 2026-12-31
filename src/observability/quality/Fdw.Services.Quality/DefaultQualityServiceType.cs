using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Operations;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Quality.Configuration;
using Fdw.Services.Quality.Logging;
using Fdw.Services.Quality.Checks;
using Fdw.Services.Quality.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Fdw.Results;

namespace Fdw.Services.Quality;

/// <summary>
/// Default quality service type that registers quality, catalog, and promotion services
/// with the dependency injection container.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(QualityServiceTypes), "Default")]
public sealed class DefaultQualityServiceType : QualityServiceTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultQualityServiceType"/> class.
    /// </summary>
    public DefaultQualityServiceType()
        : base(
            "Default",
            "Quality:Default",
            "Default Quality Services",
            "Default quality, catalog, and promotion services")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<GlossaryTermConfigurationProvider>();
        AttachesAtStart<GlossaryTermVersionConfigurationProvider>();
        AttachesAtStart<DataSetAnnotationConfigurationProvider>();

        // The data set annotation provider describes each thing in the unit of its write (FDW-6208): a host without the Descriptions service type stops at
        // Initialize with its own message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(QualityDescriptionsRegistrationLog<Fdw.Services.Abstractions.ServiceRequirement>.DescriptionWriterNotRegistered);

        // A quality rule is an evaluation attached to its data set (FDW-9497): a host without the operations service type stops at Initialize with its own message.
        Requires<IEvaluationLinks>(QualityCheckLog<Fdw.Services.Abstractions.ServiceRequirement>.EvaluationsNotRegistered);

        Configuration(builder =>
        {
            builder.Services.Configure<List<DataSetAnnotationImplementationConfiguration>>(builder.Configuration.GetSection("Catalog:DataSetAnnotation"));
            builder.Services.Configure<List<GlossaryTermImplementationConfiguration>>(builder.Configuration.GetSection("Catalog:GlossaryTerm"));
            builder.Services.Configure<List<GlossaryTermVersionImplementationConfiguration>>(builder.Configuration.GetSection("Catalog:GlossaryTermVersion"));
    
                    return Result<IHostApplicationBuilder>.Succeeded(builder);
});

        // The annotation list searches the descriptions and reads each one's own in its one query (FDW-8147): a store that holds the table and declares no
        // descriptions is refused here, not at the first list.
        Initialization((host, loggerFactory) =>
        {
            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(QualityServiceTypes.ConfigurationConnection, "DataSetAnnotation");
            return !declared.IsSuccess ? declared.PassUp<IHost>() : Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            builder.Services.AddSingleton<IGlossaryTermImplementationConfigurationProvider, GlossaryTermImplementationConfigurationProvider>(sp => new GlossaryTermImplementationConfigurationProvider(sp.GetRequiredService<ILogger<GlossaryTermImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), QualityServiceTypes.ConfigurationConnection, "catalog", "GlossaryTermConfiguration"));
            builder.Services.TryAddSingleton<GlossaryTermConfigurationProvider>(sp =>
            {
                var domain = new GlossaryTermConfigurationProvider(
                    sp.GetRequiredService<ILogger<GlossaryTermConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), QualityServiceTypes.ConfigurationConnection, "catalog", "GlossaryTerm");
                domain.Register("GlossaryTerm", sp.GetRequiredService<IGlossaryTermImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IGlossaryTermConfigurationProvider>(sp => sp.GetRequiredService<GlossaryTermConfigurationProvider>());

            builder.Services.AddSingleton<IGlossaryTermVersionImplementationConfigurationProvider, GlossaryTermVersionImplementationConfigurationProvider>(sp => new GlossaryTermVersionImplementationConfigurationProvider(sp.GetRequiredService<ILogger<GlossaryTermVersionImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), QualityServiceTypes.ConfigurationConnection, "catalog", "GlossaryTermVersionConfiguration"));
            builder.Services.TryAddSingleton<GlossaryTermVersionConfigurationProvider>(sp =>
            {
                var domain = new GlossaryTermVersionConfigurationProvider(
                    sp.GetRequiredService<ILogger<GlossaryTermVersionConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), QualityServiceTypes.ConfigurationConnection, "catalog", "GlossaryTermVersion");
                domain.Register("GlossaryTermVersion", sp.GetRequiredService<IGlossaryTermVersionImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IGlossaryTermVersionConfigurationProvider>(sp => sp.GetRequiredService<GlossaryTermVersionConfigurationProvider>());

            builder.Services.AddSingleton<IDataSetAnnotationImplementationConfigurationProvider, DataSetAnnotationImplementationConfigurationProvider>(sp => new DataSetAnnotationImplementationConfigurationProvider(sp.GetRequiredService<ILogger<DataSetAnnotationImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), QualityServiceTypes.ConfigurationConnection, "catalog", "DataSetAnnotationConfiguration"));
            builder.Services.TryAddSingleton<DataSetAnnotationConfigurationProvider>(sp =>
            {
                var domain = new DataSetAnnotationConfigurationProvider(
                    sp.GetRequiredService<ILogger<DataSetAnnotationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), QualityServiceTypes.ConfigurationConnection, "catalog", "DataSetAnnotation",
                    sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>(), sp.GetRequiredService<IDescriptionQueries>());
                domain.Register("DataSetAnnotation", sp.GetRequiredService<IDataSetAnnotationImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IDataSetAnnotationConfigurationProvider>(sp => sp.GetRequiredService<DataSetAnnotationConfigurationProvider>());

            // The checks read evaluations through the scoped evaluation services, so they are scoped too.
            builder.Services.TryAddScoped<IQualityChecks, QualityChecks>();

            builder.Services.TryAddScoped<ICatalogService, CatalogService>();
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

    }

}
