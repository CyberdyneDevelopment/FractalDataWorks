using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Abstractions.CalculationSources;
using Fdw.Services.Calculations.Commands;
using Fdw.Services.Calculations.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Options;
using Fdw.Results;
using Fdw.Services.Calculations.Logging;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;

namespace Fdw.Services.Calculations;

/// <summary>
/// Default calculation service type that registers calculation entity services
/// (ICalculationEntityService, ICalculationEntityProvider, ICalculationInputResolver,
/// the gateway-backed CalculationConfigurationProvider.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(CalculationServiceTypes), "Default")]
public sealed class DefaultCalculationServiceType : CalculationServiceTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultCalculationServiceType"/> class.
    /// </summary>
    public DefaultCalculationServiceType()
        : base(
            "Default",
            "Calculation:Default",
            "Default Calculation Services",
            "Default calculation entity, provider, input-resolver, and cache services")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<ICalculationConfigurationProvider>();
        AttachesAtStart<CalculationVersionConfigurationProvider>();

        // The calculation and version providers describe each thing in the unit of its write (FDW-6208): a host without the Descriptions service type
        // stops at Initialize with its own message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(CalculationRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        Initialization((host, loggerFactory) =>
        {
            var services = host.Services;
            var domain = services.GetRequiredService<ICalculationConfigurationProvider>();
            var attached = domain.Register("Windowed", services.GetRequiredService<IWindowedCalculationConfigurationProvider>());
            if (!attached.IsSuccess)
                return attached.PassUp<IHost>();

            // The calculation list searches the descriptions and reads each calculation's own in its one query (FDW-8145): a store that holds calculations and
            // declares no descriptions is refused here, not at the first list.
            var declared = services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(CalculationServiceTypes.ConfigurationConnection, "CalculationEntity");
            return !declared.IsSuccess ? declared.PassUp<IHost>() : Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {

            builder.Services.TryAddSingleton<ICalculationInputResolver, DefaultCalculationInputResolver>();
            builder.Services.TryAddSingleton<ICalculationEntityService, CalculationEntityService>();
            builder.Services.TryAddSingleton<ICalculationCatalogProvider, CalculationCatalogProvider>();
            builder.Services.TryAddSingleton<ICalculationEntityProvider, DefaultCalculationEntityProvider>();

            builder.Services.AddDistributedMemoryCache();

            builder.Services.AddSingleton<ICalculationConfigurationProvider, CalculationConfigurationProvider>(sp => new CalculationConfigurationProvider(sp.GetRequiredService<ILogger<CalculationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), CalculationServiceTypes.ConfigurationConnection, "calc", "CalculationEntity", ConfigurationPlacementSource.From(sp), sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>(), sp.GetRequiredService<IDescriptionQueries>()));

            // What a workspace resource or note about a calculation calls its subject (FDW-11242).
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkspaceSubjectLabelSource, CalculationSubjectLabelSource>(
                sp => new CalculationSubjectLabelSource(() => sp.GetRequiredService<ICalculationConfigurationProvider>(), sp.GetService<ILogger<CalculationSubjectLabelSource>>())));
            CalculationRegistrationLog<CalculationSubjectLabelSource>.SubjectLabelRegistered(
                loggerFactory?.CreateLogger<CalculationSubjectLabelSource>() ?? NullLogger<CalculationSubjectLabelSource>.Instance);

            builder.Services.AddSingleton<ICalculationVersionImplementationConfigurationProvider, CalculationVersionImplementationConfigurationProvider>(sp => new CalculationVersionImplementationConfigurationProvider(sp.GetRequiredService<ILogger<CalculationVersionImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), CalculationServiceTypes.ConfigurationConnection, "calc", "CalculationVersionConfiguration"));
            builder.Services.TryAddSingleton<CalculationVersionConfigurationProvider>(sp =>
            {
                var domain = new CalculationVersionConfigurationProvider(
                    sp.GetRequiredService<ILogger<CalculationVersionConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), CalculationServiceTypes.ConfigurationConnection, "calc", "CalculationVersion",
                    sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>());
                domain.Register("CalculationVersion", sp.GetRequiredService<ICalculationVersionImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<ICalculationVersionConfigurationProvider>(sp => sp.GetRequiredService<CalculationVersionConfigurationProvider>());

            builder.Services.AddSingleton<IWindowedCalculationConfigurationProvider, WindowedCalculationConfigurationProvider>(sp => new WindowedCalculationConfigurationProvider(sp.GetRequiredService<ILogger<WindowedCalculationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), CalculationServiceTypes.ConfigurationConnection, "calc", "WindowedCalculationConfiguration"));
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

    }
}
