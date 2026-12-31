using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>
/// The base of an option of <see cref="PolicyTypes"/> (FDW-9493). Through <see cref="IPolicyTypeWiring"/>, which the collection's Register and Initialize call for every option
/// (STC002: no option sets a phase of its own), it adds the type's factory, the provider of its table and its implementation service provider, decorates the domain's
/// <see cref="IPolicyServiceProvider"/> with the type under its name, and attaches the provider of its table to <see cref="PolicyConfigurationProvider"/> under its name.
/// </summary>
/// <typeparam name="TPolicy">The policy the type builds.</typeparam>
/// <typeparam name="TFactory">The type's factory. Scoped: a policy acts through services of the caller's scope.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class PolicyTypeOptionBase<TPolicy, TFactory, TConfiguration> : PolicyTypeBase<TPolicy, TFactory, TConfiguration>, IPolicyTypeWiring
    where TPolicy : IPolicy<IEvaluationSubject>
    where TFactory : class, IPolicyFactory<TPolicy, TConfiguration>
    where TConfiguration : class, IPolicyImplementationConfiguration, new()
{
    /// <summary>Initializes a new instance of the <see cref="PolicyTypeOptionBase{TPolicy, TFactory, TConfiguration}"/> class.</summary>
    /// <param name="name">The type's name, the <c>Implementation</c> of its domain rows.</param>
    /// <param name="displayName">The name the console shows.</param>
    /// <param name="description">What a policy of the type does.</param>
    /// <param name="actsOn">The names of the <c>EvaluationSubjects</c> options a policy of the type can act on.</param>
    /// <param name="actsAt">The name of the <c>PolicyMoments</c> option: when a policy of the type acts.</param>
    /// <param name="configurationFields">The members of the type's configuration beyond its name and description.</param>
    protected PolicyTypeOptionBase(
        string name,
        string displayName,
        string description,
        IReadOnlyList<string> actsOn,
        string actsAt,
        IReadOnlyList<PolicyConfigurationField> configurationFields)
        : base(name, displayName, description, actsOn, actsAt, configurationFields)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    Result<IHostApplicationBuilder> IPolicyTypeWiring.RegisterTypeServices(IHostApplicationBuilder builder)
    {
        builder.Services.TryAdd(new ServiceDescriptor(typeof(TFactory), typeof(TFactory), ServiceLifetime.Scoped));
        builder.Services.TryAddScoped<PolicyImplementationServiceProvider<TPolicy, TFactory, TConfiguration>>();
        builder.Services.TryAddSingleton(sp => new PolicyImplementationConfigurationProvider<TConfiguration>(
            sp.GetRequiredService<ILogger<PolicyImplementationConfigurationProvider<TConfiguration>>>(),
            sp.GetRequiredService<IConfigurationGatewayProvider>(),
            PolicyTypes.ConfigurationConnection,
            "workflow",
            $"{Name}PolicyConfiguration"));

        // Decorates the domain's own registration, already in builder.Services: PolicyTypes' Registration adds it before it runs the options.
        var existing = builder.Services.Single(descriptor => descriptor.ServiceType == typeof(IPolicyServiceProvider));
        builder.Services.Remove(existing);
        builder.Services.AddScoped<IPolicyServiceProvider>(sp =>
        {
            var provider = (IPolicyServiceProvider)existing.ImplementationFactory!(sp);
            var registered = provider.Register(Name, () => sp.GetRequiredService<PolicyImplementationServiceProvider<TPolicy, TFactory, TConfiguration>>());
            if (!registered.IsSuccess)
            {
                ServiceTypeLog<PolicyTypes>.OptionFactoryRegistrationFailed(
                    sp.GetService<ILoggerFactory>()?.CreateLogger<PolicyTypes>() ?? NullLogger<PolicyTypes>.Instance,
                    GetType().Name, Name, typeof(TFactory).Name, registered.CurrentMessage);

                // A factory of a container answers only a provider or an exception.
                throw new UnsuccessfulResultException(registered);
            }

            return provider;
        });

        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <inheritdoc/>
    /// <remarks>PolicyConfigurationProvider is a singleton, so this reaches the instance every later resolution sees.</remarks>
    [ReturnsResultCodes(61007, 61013, 90002, 91010)]
    [ReturnsResultCodeRange(60005, 60007)]
    [ReturnsResultCodeRange(60011, 60012)]
    Result<IHost> IPolicyTypeWiring.AttachConfigurationProvider(IHost host)
    {
        var registered = host.Services.GetRequiredService<PolicyConfigurationProvider>()
            .Register(Name, host.Services.GetRequiredService<PolicyImplementationConfigurationProvider<TConfiguration>>());
        return registered.IsSuccess ? Result<IHost>.Succeeded(host) : registered.PassUp<IHost>();
    }

    /// <inheritdoc/>
    public override IPolicyImplementationConfiguration NewConfiguration() => new TConfiguration();
}
