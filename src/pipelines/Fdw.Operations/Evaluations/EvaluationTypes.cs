using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Execution;
using Fdw.Operations.Logging;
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

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The evaluation types (FDW-9499; they replace the 1.8.0 TypeCollection of the same name): what judges a subject, a domain of service types shaped like the policy types. The
/// collection's Register adds the domain configuration provider over <c>workflow.Evaluation</c> and the domain service provider, then each option's table and factory through
/// <see cref="IEvaluationTypeWiring"/>; its Initialize attaches each option's table provider. No option sets a phase of its own (STC002). An option may live in any package
/// that references this one: the types a package judges live with what they judge.
/// </summary>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(EvaluationTypeBase<IEvaluationSubject, IEvaluator<IEvaluationSubject>, IEvaluatorFactory<IEvaluator<IEvaluationSubject>, IEvaluationImplementationConfiguration>, IEvaluationImplementationConfiguration>),
    typeof(IEvaluationType),
    typeof(EvaluationTypes),
    ServiceInterface = typeof(IEvaluatorService),
    ConfigurationInterface = typeof(IEvaluationImplementationConfiguration),
    ProviderType = typeof(EvaluationServiceProvider),
    ProviderInterface = typeof(IEvaluationServiceProvider),
    ServiceCategory = "Evaluations")]
public partial class EvaluationTypes
    : ServiceTypeCollectionBase<
        EvaluationTypeBase<IEvaluationSubject, IEvaluator<IEvaluationSubject>, IEvaluatorFactory<IEvaluator<IEvaluationSubject>, IEvaluationImplementationConfiguration>, IEvaluationImplementationConfiguration>,
        IEvaluationType>
{
    /// <summary>Gets the connection the evaluation configuration is read from: the platform store.</summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    // Configure(), Register() and Initialize() are source-generated
    static EvaluationTypes()
    {
        // The domain provider this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<EvaluationConfigurationProvider>();

        // The evaluation provider writes each description with the descriptions writer, in the unit of the write (FDW-7205): a host without the Descriptions service type
        // is refused here with a coded message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(OperationsDescriptionsRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        Registration((builder, loggerFactory) =>
        {
            var log = loggerFactory?.CreateLogger<EvaluationTypes>() ?? NullLogger<EvaluationTypes>.Instance;

            builder.Services.TryAddSingleton<EvaluationConfigurationProvider>(sp => new EvaluationConfigurationProvider(
                sp.GetRequiredService<ILogger<EvaluationConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(), ConfigurationConnection, "workflow", "Evaluation",
                sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>(), sp.GetRequiredService<IDescriptionQueries>(),
                sp.GetRequiredService<IServiceScopeFactory>()));
            builder.Services.TryAddSingleton<IEvaluationConfigurationProvider>(sp => sp.GetRequiredService<EvaluationConfigurationProvider>());
            builder.Services.TryAddSingleton<IDomainConfigurationProvider<IEvaluationImplementationConfiguration>>(sp => sp.GetRequiredService<EvaluationConfigurationProvider>());

            // The domain's own base registration goes FIRST: each option decorates it from its wiring below.
            builder.Services.AddScoped<IEvaluationServiceProvider>(sp =>
            {
                var provider = new EvaluationServiceProvider(sp.GetService<ILoggerFactory>()?.CreateLogger<EvaluationServiceProvider>() ?? NullLogger<EvaluationServiceProvider>.Instance);
                var stLogger = sp.GetService<ILoggerFactory>()?.CreateLogger<EvaluationTypes>() ?? NullLogger<EvaluationTypes>.Instance;
                ServiceTypeLog<EvaluationTypes>.DomainProviderConstructing(stLogger, nameof(EvaluationTypes), provider.GetType().Name);
                var configurations = sp.GetRequiredService<IEvaluationConfigurationProvider>();
                var attached = provider.Register(configurations);
                if (!attached.IsSuccess)
                {
                    ServiceTypeLog<EvaluationTypes>.DomainConfigurationSourceRejected(stLogger, nameof(EvaluationTypes), provider.GetType().Name, configurations.GetType().Name, attached.CurrentMessage);

                    // A factory of a container answers only a provider or an exception.
                    throw new UnsuccessfulResultException(attached);
                }

                ServiceTypeLog<EvaluationTypes>.DomainConfigurationSourceAttached(stLogger, nameof(EvaluationTypes), provider.GetType().Name, configurations.GetType().Name);
                return provider;
            });

            // The runner a subject's code calls, and the two operational tables it keeps: the open entries of rules that fire on entry (ops.EvaluationEntry) and the last
            // judgment of each evaluation on each subject (ops.EvaluationJudgment).
            builder.Services.TryAddScoped<AttachedEvaluations>(sp => new AttachedEvaluations(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), sp.GetRequiredService<IEvaluationConfigurationProvider>(), ConfigurationConnection,
                sp.GetService<ILogger<AttachedEvaluations>>()));
            builder.Services.TryAddScoped<IEvaluationEntries>(sp => new EvaluationEntryStore(
                sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<IHostPipelineRuns>().OperationalConnection, sp.GetService<ILogger<EvaluationEntryStore>>()));
            builder.Services.TryAddScoped(sp => new EvaluationJudgmentStore(
                sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<IHostPipelineRuns>().OperationalConnection, sp.GetRequiredService<IExecutionTenantScopes>(),
                sp.GetRequiredService<IAuthenticationContextAccessor>(), sp.GetService<ILogger<EvaluationJudgmentStore>>()));
            builder.Services.TryAddScoped<IEvaluationJudgments>(sp => sp.GetRequiredService<EvaluationJudgmentStore>());
            builder.Services.TryAddScoped<IEvaluationLastJudgments>(sp => sp.GetRequiredService<EvaluationJudgmentStore>());
            builder.Services.TryAddScoped(typeof(IEvaluations<>), typeof(SubjectEvaluations<>));

            foreach (var option in Options)
            {
                var optionRegistered = option.Register(builder, loggerFactory);
                if (!optionRegistered.HasSucceeded(out _))
                    return optionRegistered;
            }

            // Each type's factory, the provider of its table and its service provider, once for every option (STC002: no option sets a phase of its own). Each decorates
            // the domain's IEvaluationServiceProvider added above.
            foreach (var type in Options.OfType<IEvaluationTypeWiring>())
            {
                var wired = type.RegisterTypeServices(builder, loggerFactory);
                if (!wired.HasSucceeded(out _))
                    return wired;
            }

            // A type that states no permission for one of the three acts has no route that can hold a call to it: the host is refused, never served without it.
            string[] settings = [EvaluationPermissions.Read, EvaluationPermissions.Write, EvaluationPermissions.Delete];
            foreach (var type in Options.OfType<IEvaluationType>())
            {
                foreach (var setting in settings)
                {
                    var stated = EvaluationPermissions.Of(type, setting, log);
                    if (!stated.HasSucceeded(out var statedValue))
                        return stated.PassUp<IHostApplicationBuilder>();
                }
            }

            var declaredOptions = Options;
            var optionNames = string.Join(", ", declaredOptions.Select(option => option.Name));
            if (declaredOptions.Length == 0)
                ServiceTypeLog<EvaluationTypes>.DomainRegisteredWithNoOptions(log, nameof(EvaluationTypes), typeof(IEvaluationServiceProvider).ToString());
            else
                ServiceTypeLog<EvaluationTypes>.DomainRegistered(log, nameof(EvaluationTypes), declaredOptions.Length, optionNames, typeof(IEvaluationServiceProvider).ToString());

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

        var initializeOptions = InitializationFunc;

        // Each type's table provider is attached to the domain provider under the type's name, once for every option (STC002); a refused attach stops the host.
        Initialization((host, loggerFactory) =>
        {
            var initialized = initializeOptions(host, loggerFactory);
            if (!initialized.HasSucceeded(out _))
                return initialized;

            foreach (var type in Options.OfType<IEvaluationTypeWiring>())
            {
                var attached = type.AttachConfigurationProvider(host);
                if (!attached.HasSucceeded(out _))
                    return attached;
            }

            return Result<IHost>.Succeeded(host);
        });
    }
}
