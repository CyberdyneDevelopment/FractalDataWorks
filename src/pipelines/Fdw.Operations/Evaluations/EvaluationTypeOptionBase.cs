using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The base of an option of <see cref="EvaluationTypes"/> (FDW-9499). Through <see cref="IEvaluationTypeWiring"/>, which the collection's Register and Initialize call for
/// every option (STC002: no option sets a phase of its own), it adds the type's factory, the provider of its table and its implementation service provider, decorates the
/// domain's <see cref="IEvaluationServiceProvider"/> with the type under its name, and attaches the provider of its table to <see cref="EvaluationConfigurationProvider"/> under
/// its name.
/// </summary>
/// <typeparam name="TSubject">The subjects the type's evaluator judges.</typeparam>
/// <typeparam name="TEvaluator">The evaluator the type builds.</typeparam>
/// <typeparam name="TFactory">The type's factory. Scoped: an evaluator measures through services of the caller's scope.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class EvaluationTypeOptionBase<TSubject, TEvaluator, TFactory, TConfiguration>
    : EvaluationTypeBase<TSubject, TEvaluator, TFactory, TConfiguration>, IEvaluationTypeWiring
    where TSubject : IEvaluationSubject
    where TEvaluator : IEvaluator<TSubject>
    where TFactory : class, IEvaluatorFactory<TEvaluator, TConfiguration>
    where TConfiguration : class, IEvaluationImplementationConfiguration, new()
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationTypeOptionBase{TSubject, TEvaluator, TFactory, TConfiguration}"/> class.</summary>
    /// <param name="name">The type's name, the <c>Implementation</c> of its domain rows.</param>
    /// <param name="displayName">The name the console shows.</param>
    /// <param name="description">What an evaluation of the type watches.</param>
    /// <param name="judges">The names of the <c>EvaluationSubjects</c> options an evaluation of the type judges.</param>
    /// <param name="fields">The values its evaluator measures.</param>
    /// <param name="configurationFields">The members of the type's configuration beyond what every evaluation states.</param>
    protected EvaluationTypeOptionBase(
        string name,
        string displayName,
        string description,
        IReadOnlyList<string> judges,
        IReadOnlyList<EvaluationField> fields,
        IReadOnlyList<EvaluationConfigurationField> configurationFields)
        : base(name, displayName, description, judges, fields, configurationFields)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    Result<IHostApplicationBuilder> IEvaluationTypeWiring.RegisterTypeServices(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        var own = RegisterOwnServices(builder, loggerFactory);
        if (!own.HasSucceeded(out _))
        {
            return own;
        }

        builder.Services.TryAdd(new ServiceDescriptor(typeof(TFactory), typeof(TFactory), ServiceLifetime.Scoped));
        builder.Services.TryAddScoped<EvaluationImplementationServiceProvider<TEvaluator, TFactory, TConfiguration>>();
        builder.Services.TryAddSingleton(sp => new EvaluationTypeConfigurationProvider<TConfiguration>(
            sp.GetRequiredService<ILogger<EvaluationTypeConfigurationProvider<TConfiguration>>>(),
            sp.GetRequiredService<IConfigurationGatewayProvider>(),
            EvaluationTypes.ConfigurationConnection,
            "workflow",
            $"{Name}EvaluationConfiguration"));

        // Decorates the domain's own registration, already in builder.Services: EvaluationTypes' Registration adds it before it runs the options.
        var existing = builder.Services.Single(descriptor => descriptor.ServiceType == typeof(IEvaluationServiceProvider));
        builder.Services.Remove(existing);
        builder.Services.AddScoped<IEvaluationServiceProvider>(sp =>
        {
            var provider = (IEvaluationServiceProvider)existing.ImplementationFactory!(sp);
            var registered = provider.Register(Name, () => sp.GetRequiredService<EvaluationImplementationServiceProvider<TEvaluator, TFactory, TConfiguration>>());
            if (!registered.IsSuccess)
            {
                ServiceTypeLog<EvaluationTypes>.OptionFactoryRegistrationFailed(
                    sp.GetService<ILoggerFactory>()?.CreateLogger<EvaluationTypes>() ?? NullLogger<EvaluationTypes>.Instance,
                    GetType().Name, Name, typeof(TFactory).Name, registered.CurrentMessage);

                // A factory of a container answers only a provider or an exception.
                throw new UnsuccessfulResultException(registered);
            }

            return provider;
        });

        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <inheritdoc/>
    /// <remarks>EvaluationConfigurationProvider is a singleton, so this reaches the instance every later resolution sees.</remarks>
    [ReturnsResultCodes(61007, 61013, 90002, 91010)]
    [ReturnsResultCodeRange(60005, 60007)]
    [ReturnsResultCodeRange(60011, 60012)]
    Result<IHost> IEvaluationTypeWiring.AttachConfigurationProvider(IHost host)
    {
        var registered = host.Services.GetRequiredService<EvaluationConfigurationProvider>()
            .Register(Name, host.Services.GetRequiredService<EvaluationTypeConfigurationProvider<TConfiguration>>());
        return !registered.IsSuccess ? registered.PassUp<IHost>() : Result<IHost>.Succeeded(host);
    }

    /// <inheritdoc/>
    public override IEvaluationConfiguration NewConfiguration() => new TConfiguration();

    /// <summary>
    /// Registers the services of the type's own (FDW-9501), such as a store its evaluators read or a setting read once from the host's configuration. Called once, before
    /// the type's factory is registered; a type registers its own services here, never with an extension method of its own.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="loggerFactory">The host's logger factory.</param>
    /// <returns>The builder, or the failure that stops the host.</returns>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result<IHostApplicationBuilder> RegisterOwnServices(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
        => Result<IHostApplicationBuilder>.Succeeded(builder);
}
