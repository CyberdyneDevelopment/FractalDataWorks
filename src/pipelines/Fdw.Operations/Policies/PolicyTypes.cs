using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>
/// The policy types (FDW-9493; they replace the <c>ResultPolicies</c> TypeCollection): what a rule of an evaluation does when it fires, a domain of service types shaped like the
/// connection and notification types. The collection's Register adds the domain configuration provider over <c>workflow.Policy</c>, the domain service provider,
/// <see cref="IPolicies"/> and <see cref="IPolicyHolds"/>, then each option's table and factory through <see cref="IPolicyTypeWiring"/>; its Initialize attaches each option's
/// table provider. No option sets a phase of its own (STC002).
/// </summary>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(PolicyTypeBase<IPolicy<IEvaluationSubject>, IPolicyFactory<IPolicy<IEvaluationSubject>, IPolicyImplementationConfiguration>, IPolicyImplementationConfiguration>),
    typeof(IPolicyType),
    typeof(PolicyTypes),
    ServiceInterface = typeof(IPolicy<IEvaluationSubject>),
    ConfigurationInterface = typeof(IPolicyImplementationConfiguration),
    ProviderType = typeof(PolicyServiceProvider),
    ProviderInterface = typeof(IPolicyServiceProvider),
    ServiceCategory = "Policies",
    RestrictToCurrentCompilation = true)]
public partial class PolicyTypes
    : ServiceTypeCollectionBase<
        PolicyTypeBase<IPolicy<IEvaluationSubject>, IPolicyFactory<IPolicy<IEvaluationSubject>, IPolicyImplementationConfiguration>, IPolicyImplementationConfiguration>,
        IPolicyType>
{
    /// <summary>Gets the connection the policy configuration is read from: the platform store.</summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    // Configure(), Register() and Initialize() are source-generated
    static PolicyTypes()
    {
        // The domain provider this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<PolicyConfigurationProvider>();
        // The policy provider writes each description with the descriptions writer, in the unit of the write: a host without the Descriptions service type is refused here.
        Requires<IDescriptionWriter>(PolicyLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        Registration((builder, loggerFactory) =>
        {
            var log = loggerFactory?.CreateLogger<PolicyTypes>() ?? NullLogger<PolicyTypes>.Instance;

            builder.Services.TryAddSingleton<PolicyConfigurationProvider>(sp => new PolicyConfigurationProvider(
                sp.GetRequiredService<ILogger<PolicyConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(), ConfigurationConnection, "workflow", "Policy",
                sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>(), sp.GetRequiredService<IDescriptionQueries>()));
            builder.Services.TryAddSingleton<IPolicyConfigurationProvider>(sp => sp.GetRequiredService<PolicyConfigurationProvider>());
            builder.Services.TryAddSingleton<IDomainConfigurationProvider<IPolicyImplementationConfiguration>>(sp => sp.GetRequiredService<PolicyConfigurationProvider>());

            // The domain's own base registration goes FIRST: each option decorates it from its own Register below.
            builder.Services.AddScoped<IPolicyServiceProvider>(sp =>
            {
                var provider = new PolicyServiceProvider(sp.GetService<ILoggerFactory>()?.CreateLogger<PolicyServiceProvider>() ?? NullLogger<PolicyServiceProvider>.Instance);
                var stLogger = sp.GetService<ILoggerFactory>()?.CreateLogger<PolicyTypes>() ?? NullLogger<PolicyTypes>.Instance;
                ServiceTypeLog<PolicyTypes>.DomainProviderConstructing(stLogger, nameof(PolicyTypes), provider.GetType().Name);
                var configurations = sp.GetRequiredService<IPolicyConfigurationProvider>();
                var attached = provider.Register(configurations);
                if (!attached.IsSuccess)
                {
                    ServiceTypeLog<PolicyTypes>.DomainConfigurationSourceRejected(stLogger, nameof(PolicyTypes), provider.GetType().Name, configurations.GetType().Name, attached.CurrentMessage);

                    // A factory of a container answers only a provider or an exception.
                    throw new UnsuccessfulResultException(attached);
                }

                ServiceTypeLog<PolicyTypes>.DomainConfigurationSourceAttached(stLogger, nameof(PolicyTypes), provider.GetType().Name, configurations.GetType().Name);

                return provider;
            });

            // The holds and pauses a policy keeps open, in the operational store (ops.PolicyHold).
            builder.Services.TryAddScoped<IPolicyHolds>(sp => new PolicyHoldStore(
                sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<IHostPipelineRuns>().OperationalConnection, sp.GetRequiredService<IExecutionTenantScopes>(),
                sp.GetRequiredService<IAuthenticationContextAccessor>(), sp.GetService<ILogger<PolicyHoldStore>>()));
            builder.Services.TryAddScoped<IPolicies>(sp => new PolicyActions(
                sp.GetRequiredService<IPolicyConfigurationProvider>(), sp.GetRequiredService<IPolicyServiceProvider>(), sp.GetRequiredService<IPolicyHolds>(),
                sp.GetService<ILogger<PolicyActions>>()));

            foreach (var option in Options)
            {
                var optionRegistered = option.Register(builder, loggerFactory);
                if (!optionRegistered.IsSuccess)
                    return optionRegistered;
            }

            // Each type's factory, the provider of its table and its service provider, once for every option (STC002: no option sets a phase of its own). Each decorates
            // the domain's IPolicyServiceProvider added above.
            foreach (var type in Options.OfType<IPolicyTypeWiring>())
            {
                var wired = type.RegisterTypeServices(builder);
                if (!wired.IsSuccess)
                    return wired;
            }

            var declaredOptions = Options;
            var optionNames = string.Join(", ", declaredOptions.Select(option => option.Name));
            if (declaredOptions.Length == 0)
                ServiceTypeLog<PolicyTypes>.DomainRegisteredWithNoOptions(log, nameof(PolicyTypes), typeof(IPolicyServiceProvider).ToString());
            else
                ServiceTypeLog<PolicyTypes>.DomainRegistered(log, nameof(PolicyTypes), declaredOptions.Length, optionNames, typeof(IPolicyServiceProvider).ToString());

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

        var initializeOptions = InitializationFunc;

        // Each type's table provider is attached to the domain provider under the type's name, once for every option (STC002); a refused attach stops the host.
        Initialization((host, loggerFactory) =>
        {
            var initialized = initializeOptions(host, loggerFactory);
            if (!initialized.IsSuccess)
                return initialized;

            foreach (var type in Options.OfType<IPolicyTypeWiring>())
            {
                var attached = type.AttachConfigurationProvider(host);
                if (!attached.IsSuccess)
                    return attached;
            }

            // The policy list searches the descriptions (FDW-9493): a store that holds policies and declares no descriptions is refused here, not at the first list.
            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(ConfigurationConnection, "Policy");
            return declared.IsSuccess ? Result<IHost>.Succeeded(host) : declared.PassUp<IHost>();
        });
    }
}
