using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Services.ExternalIdentityProviders.Abstractions;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Linq;
using Fdw.Results;
using Microsoft.Extensions.Hosting;

using Fdw.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.ExternalIdentityProviders.Commands;
using Fdw.Services.ExternalIdentityProviders.Binding;

namespace Fdw.Services.ExternalIdentityProviders;

/// <summary>
/// Collection of external identity provisioner service types. Collected by PlatformServices like
/// every other domain — no host registers it by hand. Config-selected: a (tenant, external provider)
/// pair binds to
/// exactly one active <c>sec.ExternalIdentityProvisioner</c> row via
/// <c>ExternalIdentityProvisionerBindingConfigurationProvider</c>.
/// </summary>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(ExternalIdentityProvisionerTypeBase<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration, IExternalIdentityProvisionerFactory<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration>>),
    typeof(IExternalIdentityProvisionerType),
    typeof(ExternalIdentityProvisionerTypes),
    ServiceInterface = typeof(IExternalIdentityProvisioner),
    ProviderType = typeof(ExternalIdentityProvisionerServiceProvider),
    ProviderInterface = typeof(IDomainServiceProvider<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration>),
    ServiceCategory = "ExternalIdentityProvisioner")]
public partial class ExternalIdentityProvisionerTypes : ServiceTypeCollectionBase<
    ExternalIdentityProvisionerTypeBase<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration, IExternalIdentityProvisionerFactory<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration>>,
    IExternalIdentityProvisionerType>
{
    /// <summary>
    /// The connection this domain's configuration rows are read from and written to.
    /// </summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    // Configure(), Register(), Initialize() are source-generated.

    /// <summary>
    /// Sets this collection's Register body: the option collect, then this domain's provider.
    /// </summary>
    /// <remarks>
    /// The provider is one registration for the whole collection and this declaration already names it,
    /// so the body that registers it is written here beside the declaration. Setting it as the phase's
    /// body is what makes it replaceable: an application calling <c>Registration(...)</c> replaces the
    /// collect and this registration together, which is the correct semantic for a host taking over phase 2.
    /// </remarks>
    static ExternalIdentityProvisionerTypes()
    {
        // The domain providers this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<ExternalIdentityProvisionerBindingConfigurationProvider>();
        AttachesAtStart<IExternalIdentityProvisionerConfigurationProvider>();

        var providerService = typeof(IDomainServiceProvider<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration>).ToString();

        Registration((builder, loggerFactory) =>
        {
            var log = loggerFactory?.CreateLogger<ExternalIdentityProvisionerTypes>() ?? NullLogger<ExternalIdentityProvisionerTypes>.Instance;

            builder.Services.AddSingleton<IExternalIdentityProvisionerBindingImplementationConfigurationProvider, ExternalIdentityProvisionerBindingImplementationConfigurationProvider>(sp => new ExternalIdentityProvisionerBindingImplementationConfigurationProvider(sp.GetRequiredService<ILogger<ExternalIdentityProvisionerBindingImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), ExternalIdentityProvisionerTypes.ConfigurationConnection, "sec", "ExternalIdentityProvisionerBindingConfiguration"));
            builder.Services.TryAddSingleton<ExternalIdentityProvisionerBindingConfigurationProvider>(sp =>
            {
                var domain = new ExternalIdentityProvisionerBindingConfigurationProvider(
                    sp.GetRequiredService<ILogger<ExternalIdentityProvisionerBindingConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), ExternalIdentityProvisionerTypes.ConfigurationConnection, "sec", "ExternalIdentityProvisionerBinding");
                domain.Register("ExternalIdentityProvisionerBinding", sp.GetRequiredService<IExternalIdentityProvisionerBindingImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IExternalIdentityProvisionerBindingConfigurationProvider>(sp => sp.GetRequiredService<ExternalIdentityProvisionerBindingConfigurationProvider>());




            builder.Services.AddSingleton<IExternalIdentityProvisionerConfigurationProvider, ExternalIdentityProvisionerConfigurationProvider>(sp => new ExternalIdentityProvisionerConfigurationProvider(sp.GetRequiredService<ILogger<ExternalIdentityProvisionerConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), ExternalIdentityProvisionerTypes.ConfigurationConnection, "sec", "ExternalIdentityProvisioner"));

            builder.Services.AddScoped<IDomainServiceProvider<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration>>(sp =>
            {
                var provider = new ExternalIdentityProvisionerServiceProvider(
                    sp.GetService<ILoggerFactory>()?.CreateLogger<ExternalIdentityProvisionerServiceProvider>()
                    ?? NullLogger<ExternalIdentityProvisionerServiceProvider>.Instance);

                var stLogger = sp.GetService<ILoggerFactory>()?.CreateLogger<ExternalIdentityProvisionerTypes>()
                    ?? NullLogger<ExternalIdentityProvisionerTypes>.Instance;
                ServiceTypeLog<ExternalIdentityProvisionerTypes>.DomainProviderConstructing(stLogger, nameof(ExternalIdentityProvisionerTypes), provider.GetType().Name);
                var cfgProvider = sp.GetService<IExternalIdentityProvisionerConfigurationProvider>();
                try
                {
                    if (cfgProvider is not null)
                    {
                        var domainResult = provider.Register(cfgProvider);
                        if (!domainResult.IsSuccess)
                        {
                            throw new UnsuccessfulResultException(domainResult);
                        }

                        ServiceTypeLog<ExternalIdentityProvisionerTypes>.DomainConfigurationSourceAttached(stLogger, nameof(ExternalIdentityProvisionerTypes), provider.GetType().Name, cfgProvider.GetType().Name);
                    }
                    else
                    {
                        ServiceTypeLog<ExternalIdentityProvisionerTypes>.DomainHasNoConfigurationSource(
                            stLogger,
                            nameof(ExternalIdentityProvisionerTypes),
                            provider.GetType().Name,
                            typeof(IImplementationConfigurationProvider<IExternalIdentityProvisionerImplementationConfiguration>).ToString());
                    }
                }
                catch (Exception ex)
                {
                    ServiceTypeLog<ExternalIdentityProvisionerTypes>.FactoryRegistrationException(stLogger, ex, nameof(ExternalIdentityProvisionerTypes));
                    throw;
                }

                return provider;
            });

            // Published under the domain-named interface as well as the closed generic: a caller
            // asking for IExternalIdentityProvisionerServiceProvider states which domain it needs,
            // rather than a shape another IDomainServiceProvider<TService, TConfig> could also
            // satisfy — and it has to be the SAME instance the closed generic resolves, or a caller
            // reached through this name would register against a provider whose factories the one
            // reached through the closed generic never sees.
            builder.Services.TryAddScoped<IExternalIdentityProvisionerServiceProvider>(sp =>
                (IExternalIdentityProvisionerServiceProvider)sp.GetRequiredService<
                    IDomainServiceProvider<IExternalIdentityProvisioner, IExternalIdentityProvisionerImplementationConfiguration>>());

            foreach (var option in Options)
            {
                var optionRegistered = option.Register(builder, loggerFactory);
                if (!optionRegistered.HasSucceeded(out _))
                    return optionRegistered;
            }

            var declaredOptions = Options;
            var optionNames = string.Join(", ", declaredOptions.Select(option => option.Name));

            ServiceTypeLog<ExternalIdentityProvisionerTypes>.DomainOptionsCollected(log, nameof(ExternalIdentityProvisionerTypes), declaredOptions.Length, optionNames);
            ServiceTypeLog<ExternalIdentityProvisionerTypes>.DomainProviderDeclared(log, nameof(ExternalIdentityProvisionerTypes), providerService);

            if (declaredOptions.Length == 0)
                ServiceTypeLog<ExternalIdentityProvisionerTypes>.DomainRegisteredWithNoOptions(log, nameof(ExternalIdentityProvisionerTypes), providerService);
            else
                ServiceTypeLog<ExternalIdentityProvisionerTypes>.DomainRegistered(log, nameof(ExternalIdentityProvisionerTypes), declaredOptions.Length, optionNames, providerService);

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }
}
