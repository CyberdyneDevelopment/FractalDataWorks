using Fdw.Configuration;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.ServiceTypes.Logging;
using Fdw.Services.Abstractions;
using Fdw.Services.Identity.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Identity.Logging;
using Fdw.Services.Identity.Commands;

namespace Fdw.Services.Identity;

/// <summary>
/// Collection of managed identity mechanisms — the ways this process can prove its own identity to
/// an external authority in order to call a peer.
/// </summary>
/// <remarks>
/// Unlike <c>TokenManagerTypes</c>, this domain is not a single declared choice: a deployment may
/// hold several identity configurations at once (a different service account per peer, or a
/// federated CI identity alongside a long-lived service identity), each resolved by name through the
/// provider. So it is collected by PlatformServices like every other multi-instance domain.
/// </remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(IdentityServiceTypeBase<IIdentityService, IIdentityServiceImplementationConfiguration, IIdentityServiceFactory<IIdentityService, IIdentityServiceImplementationConfiguration>>),
    typeof(IIdentityServiceType),
    typeof(IdentityServiceTypes),
    ServiceInterface = typeof(IIdentityService),
    ProviderType = typeof(IdentityServiceProvider),
    ProviderInterface = typeof(IIdentityServiceProvider),
    ServiceCategory = "Identity")]
public partial class IdentityServiceTypes : ServiceTypeCollectionBase<
    IdentityServiceTypeBase<IIdentityService, IIdentityServiceImplementationConfiguration, IIdentityServiceFactory<IIdentityService, IIdentityServiceImplementationConfiguration>>,
    IIdentityServiceType>
{
    /// <summary>
    /// The connection this domain's configuration rows are read from and written to.
    /// </summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    /// <summary>
    /// How long a token-endpoint call may take before it is treated as unreachable.
    /// </summary>
    /// <remarks>
    /// Why bounded, and why short: this call sits in front of an outbound request that has its own
    /// deadline. An unbounded wait here turns a slow identity provider into a stalled caller, which is
    /// harder to diagnose than a clean failure. A deployment sets this before the host registers
    /// services.
    /// </remarks>
    public static TimeSpan TokenEndpointTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long before actual expiry a token stops being served from cache.
    /// </summary>
    /// <remarks>
    /// Headroom for the in-flight request, not a policy tuned per identity. It must exceed the round
    /// trip to the peer; 60 seconds covers that with room for clock skew between FDW and the issuer.
    /// A deployment sets this before the host registers services.
    /// </remarks>
    public static TimeSpan TokenRefreshSkew { get; set; } = TimeSpan.FromSeconds(60);

    // Configure(), Register(), Initialize() are source-generated.

    /// <summary>
    /// Sets this collection's Register body: the option collect, then this domain's provider, its
    /// configuration provider, and the token cache the options share.
    /// </summary>
    /// <remarks>
    /// The provider is one registration for the whole collection and this declaration already names
    /// it, so the body that registers it is written here beside the declaration. Setting it as the
    /// phase's body is what makes it replaceable: an application calling <c>Registration(...)</c>
    /// replaces the collect and these registrations together.
    /// </remarks>
    static IdentityServiceTypes()
    {
        // The domain providers this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<IIdentityServiceConfigurationProvider>();

        var providerService = typeof(IIdentityServiceProvider).ToString();

        // The identity provider writes each identity's description with the descriptions writer, in the unit of the write (FDW-6208): a host that registered this collection without the
        // Descriptions service type is refused here with a coded message, never given a provider that fails on its first save. Checked once at Initialize, after every registration.
        Requires<IDescriptionWriter>(IdentityDescriptionsRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        var initializeOptions = InitializationFunc;

        // The identity list searches the descriptions in its one query (FDW-8145): a store that holds identities and declares no descriptions is refused here, not at
        // the first search.
        Initialization((host, loggerFactory) =>
        {
            var initialized = initializeOptions(host, loggerFactory);
            if (!initialized.HasSucceeded(out _))
                return initialized;

            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(ConfigurationConnection, "Identity");
            return !declared.IsSuccess ? declared.PassUp<IHost>() : Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            var log = loggerFactory?.CreateLogger<IdentityServiceTypes>() ?? NullLogger<IdentityServiceTypes>.Instance;

            builder.Services.TryAddSingleton<IIdentityServiceConfigurationProvider>(sp =>
                new IdentityServiceConfigurationProvider(
                    sp.GetService<ILogger<IdentityServiceConfigurationProvider>>()!,
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), IdentityServiceTypes.ConfigurationConnection, "sec", "Identity",
                    sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionQueries>()));
            builder.Services.TryAddSingleton<IdentityServiceConfigurationProvider>(
                sp => (IdentityServiceConfigurationProvider)sp.GetRequiredService<IIdentityServiceConfigurationProvider>());

            builder.Services.AddSingleton<IIdentityTokenCache>(sp =>
                new IdentityTokenCache(
                    sp.GetService<ILoggerFactory>()?.CreateLogger<IdentityTokenCache>()
                    ?? NullLogger<IdentityTokenCache>.Instance,
                    TokenRefreshSkew));

            // The domain's own base registration goes FIRST -- each option decorates this
            // registration (wraps its factory) from its own Register() call below, so it has to
            // already exist in builder.Services by the time that runs.
            builder.Services.AddScoped<IIdentityServiceProvider>(sp =>
            {
                var provider = new IdentityServiceProvider(
                    sp.GetService<ILoggerFactory>()?.CreateLogger<IdentityServiceProvider>()
                    ?? NullLogger<IdentityServiceProvider>.Instance,
                    // Absent where no configuration gateway is registered; an identity that states a slot placeholder is then refused (FDW-8433).
                    sp.GetService<ISlotValues>());

                var stLogger = sp.GetService<ILoggerFactory>()?.CreateLogger<IdentityServiceTypes>()
                    ?? NullLogger<IdentityServiceTypes>.Instance;
                ServiceTypeLog<IdentityServiceTypes>.DomainProviderConstructing(stLogger, nameof(IdentityServiceTypes), provider.GetType().Name);
                try
                {
                    if (sp.GetService<IIdentityServiceConfigurationProvider>() is { } cfgProvider)
                    {
                        var domainResult = provider.Register(cfgProvider);
                        if (!domainResult.IsSuccess)
                        {
                            throw new UnsuccessfulResultException(domainResult);
                        }

                        ServiceTypeLog<IdentityServiceTypes>.DomainConfigurationSourceAttached(stLogger, nameof(IdentityServiceTypes), provider.GetType().Name, cfgProvider.GetType().Name);
                    }
                    else
                    {
                        ServiceTypeLog<IdentityServiceTypes>.DomainHasNoConfigurationSource(
                            stLogger,
                            nameof(IdentityServiceTypes),
                            provider.GetType().Name,
                            typeof(IIdentityServiceConfigurationProvider).ToString());
                    }
                }
                catch (Exception ex)
                {
                    ServiceTypeLog<IdentityServiceTypes>.FactoryRegistrationException(stLogger, ex, nameof(IdentityServiceTypes));
                    throw;
                }

                return provider;
            });

            foreach (var option in Options)
            {
                var optionRegistered = option.Register(builder, loggerFactory);
                if (!optionRegistered.HasSucceeded(out _))
                    return optionRegistered;
            }

            var declaredOptions = Options;
            var optionNames = string.Join(", ", declaredOptions.Select(option => option.Name));

            ServiceTypeLog<IdentityServiceTypes>.DomainOptionsCollected(log, nameof(IdentityServiceTypes), declaredOptions.Length, optionNames);
            ServiceTypeLog<IdentityServiceTypes>.DomainProviderDeclared(log, nameof(IdentityServiceTypes), providerService);

            if (declaredOptions.Length == 0)
                ServiceTypeLog<IdentityServiceTypes>.DomainRegisteredWithNoOptions(log, nameof(IdentityServiceTypes), providerService);
            else
                ServiceTypeLog<IdentityServiceTypes>.DomainRegistered(log, nameof(IdentityServiceTypes), declaredOptions.Length, optionNames, providerService);

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }
}
