using System;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Commands;
using Fdw.Operations.Configuration;
using Fdw.Operations.Escalation;
using Fdw.Operations.Execution;
using Fdw.Operations.Logging;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.ServiceTypes;
using Fdw.Services.Settings;
using Fdw.Services.Users.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Fdw.Results;

using Fdw.Services.Results;

using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Operations.Audit;

namespace Fdw.Operations;

/// <summary>
/// Default operations service type. Registers execution tracking (IExecutionTracker),
/// escalation (IEscalationService), and the gateway-backed EscalationConfigurationProvider.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(OperationsServiceTypes), "Default")]
public sealed class DefaultOperationsServiceType : OperationsServiceTypeBase
{
    // The shipped value of each setting that widens what a caller reaches (FDW-8429, FDW-8194): off. A host changes one with
    // ServiceTypeDefaults.Override before Register, and a server setting row wins.
    private static readonly IReadOnlyDictionary<string, object> Defaults = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        [SettingDefinitions.GlobalWorkloadReachesEveryTenant] = false,
        [SettingDefinitions.GlobalRunReachesSystemTenant] = false,
        [SettingDefinitions.GlobalCallerReachesSystemTenant] = false,

        // Which tenant a person's manual trigger records its run in (FDW-8428): the person's own, as before the setting existed.
        [SettingDefinitions.ManualTriggerRecordsTenantOf] = "Caller",
    };

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => Defaults;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultOperationsServiceType"/> class.
    /// </summary>
    public DefaultOperationsServiceType()
        : base(
            "Default",
            "Operations:Default",
            "Default Operations Services",
            "Execution tracking, escalation, and escalation-policy configuration")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<EscalationConfigurationProvider>();
        AttachesAtStart<EvaluationConfigurationProvider>();

        // The escalation policy and evaluation providers write each description with the descriptions writer, in the unit of the write (FDW-7205): a host that registered this
        // option without the Descriptions service type is refused here with a coded message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(OperationsDescriptionsRegistrationLog.DescriptionWriterNotRegistered);

        // What a caller reaches among execution items is read from the server settings (FDW-8429).
        Requires<IServerSettingConfigurationProvider>(OperationsReachRegistrationLog.ServerSettingsNotRegistered);

        // The implementation provider is registered under every evaluation type, since the Implementation of an evaluation row is the type's name (FDW-3936). Done here, after
        // Build, so a type that cannot be registered stops the host with a failed result instead of throwing out of a singleton factory.
        Initialization((host, loggerFactory) =>
        {
            var domain = host.Services.GetRequiredService<EvaluationConfigurationProvider>();
            var implementation = host.Services.GetRequiredService<IEvaluationImplementationConfigurationProvider>();
            foreach (var type in EvaluationTypes.All())
            {
                var registered = domain.Register(type.Name, implementation);
                if (registered.IsFailure)
                {
                    return registered.ToNewResult<IHost>();
                }
            }

            // The evaluation list searches the descriptions and reads each evaluation's own in its one query (FDW-8146): a store that holds evaluations and declares no
            // descriptions is refused here, not at the first list.
            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(OperationsServiceTypes.ConfigurationConnection, "Evaluation");
            if (declared.IsFailure)
            {
                return declared.ToNewResult<IHost>();
            }

            // An operator reads at start which settings widen what callers reach, and a host that cannot honor one stops here (FDW-8429).
            // VSTHRD002: Initialization is a synchronous phase by contract, and this runs once at start before any request exists to deadlock against.
#pragma warning disable VSTHRD002
            var reported = host.Services.GetRequiredService<IExecutionTenantScopes>().ReportWidenedReach(CancellationToken.None)
                .ConfigureAwait(false).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
            return reported.IsFailure ? reported.ToNewResult<IHost>() : GenericResult<IHost>.Success(host);
        });

        Registration((builder, loggerFactory) =>
        {
            if (OperationsServiceTypes.LatestRunsChunkSize < 1)
            {
                return GenericResult<IHostApplicationBuilder>.Failure(
                    OperationsLog.LatestRunsChunkSizeInvalid((loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultOperationsServiceType>(), OperationsServiceTypes.LatestRunsChunkSize));
            }

            // What each setting that widens a caller's reach is where no server setting row states it: the host's override, else the shipped value.
            var settingsLog = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultOperationsServiceType>();
            var reachDefaults = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var setting in ExecutionReachSettings.All())
            {
                var stated = DeclaredSetting.Flag(this, setting.Name, settingsLog);
                if (stated.IsFailure)
                {
                    return stated.ToNewResult<IHostApplicationBuilder>();
                }

                reachDefaults[setting.Name] = stated.Value;
            }

            var triggerTenant = DeclaredSetting.Name(this, SettingDefinitions.ManualTriggerRecordsTenantOf, settingsLog);
            if (triggerTenant.IsFailure)
            {
                return triggerTenant.ToNewResult<IHostApplicationBuilder>();
            }

            reachDefaults[SettingDefinitions.ManualTriggerRecordsTenantOf] = triggerTenant.Value!;

            builder.Services.TryAddSingleton<ExecutionTenantScopes>(sp => new ExecutionTenantScopes(
                sp.GetRequiredService<IServerSettingConfigurationProvider>(), sp.GetRequiredService<IAuthenticationContextAccessor>(), reachDefaults,
                sp.GetService<IUserTenantsHeld>(), sp.GetService<ILogger<ExecutionTenantScopes>>()));
            builder.Services.TryAddSingleton<IExecutionTenantScopes>(sp => sp.GetRequiredService<ExecutionTenantScopes>());
            builder.Services.TryAddSingleton<IExecutionReachFacts>(sp => sp.GetRequiredService<ExecutionTenantScopes>());
            builder.Services.TryAddSingleton<IManualTriggerTenants>(sp => new ManualTriggerTenants(
                sp.GetRequiredService<IExecutionReachFacts>(), sp.GetService<ILogger<ManualTriggerTenants>>()));

            builder.Services.AddSingleton<IEscalationPolicyImplementationConfigurationProvider, EscalationPolicyImplementationConfigurationProvider>(sp => new EscalationPolicyImplementationConfigurationProvider(sp.GetRequiredService<ILogger<EscalationPolicyImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), OperationsServiceTypes.ConfigurationConnection, "workflow", "EscalationPolicyConfiguration"));
            builder.Services.TryAddSingleton<EscalationConfigurationProvider>(sp =>
            {
                var domain = new EscalationConfigurationProvider(
                    sp.GetRequiredService<ILogger<EscalationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), OperationsServiceTypes.ConfigurationConnection, "workflow", "EscalationPolicy",
                    sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>());
                domain.Register("EscalationPolicy", sp.GetRequiredService<IEscalationPolicyImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IEscalationConfigurationProvider>(sp => sp.GetRequiredService<EscalationConfigurationProvider>());


            // The evaluations (FDW-3936).
            builder.Services.AddSingleton<IEvaluationImplementationConfigurationProvider, EvaluationImplementationConfigurationProvider>(sp => new EvaluationImplementationConfigurationProvider(sp.GetRequiredService<ILogger<EvaluationImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), OperationsServiceTypes.ConfigurationConnection, "workflow", "EvaluationConfiguration"));
            builder.Services.TryAddSingleton<EvaluationConfigurationProvider>(sp => new EvaluationConfigurationProvider(
                sp.GetRequiredService<ILogger<EvaluationConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(), OperationsServiceTypes.ConfigurationConnection, "workflow", "Evaluation",
                sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionQueries>()));
            builder.Services.TryAddSingleton<IEvaluationConfigurationProvider>(sp => sp.GetRequiredService<EvaluationConfigurationProvider>());
            builder.Services.TryAddScoped<IEvaluationSource>(sp => new EvaluationSource(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), sp.GetRequiredService<IEvaluationConfigurationProvider>(),
                OperationsServiceTypes.ConfigurationConnection, sp.GetRequiredService<ILoggerFactory>().CreateLogger<EvaluationSource>()));
            builder.Services.TryAddSingleton<ICitedConfigurations, CitedConfigurations>();
            builder.Services.TryAddScoped<IEvaluationLinks>(sp => new EvaluationLinks(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), sp.GetRequiredService<IEvaluationConfigurationProvider>(),
                sp.GetRequiredService<ICitedConfigurations>(), OperationsServiceTypes.ConfigurationConnection, sp.GetRequiredService<ILoggerFactory>().CreateLogger<EvaluationLinks>()));
            builder.Services.TryAddScoped<IEvaluationNotifier>(sp => new EvaluationNotifier(
                sp.GetService<INotificationServiceProvider>(), sp.GetService<INotificationRuleConfigurationProvider>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger<EvaluationNotifier>()));
            builder.Services.TryAddSingleton<EvaluationEntryTracker>();
            builder.Services.TryAddScoped<IEvaluator>(sp => new Evaluator(
                sp.GetRequiredService<IEvaluationSource>(), sp, sp.GetRequiredService<EvaluationEntryTracker>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger<Evaluator>()));
            builder.Services.TryAddScoped(typeof(IEvaluator<>), typeof(Evaluator<>));

            builder.Services.TryAddScoped<IExecutionTracker>(sp =>
            {
                var lf = sp.GetRequiredService<ILoggerFactory>();
                var notificationProvider = sp.GetService<INotificationServiceProvider>();
                var ruleProvider = sp.GetService<INotificationRuleConfigurationProvider>();
                return new ExecutionTrackingService(
                    sp.GetRequiredService<IDataGatewayProvider>(), lf, sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetRequiredService<IExecutionTenantScopes>(), OperationsServiceTypes.OperationalConnection, notificationProvider, ruleProvider, OperationsServiceTypes.LatestRunsChunkSize);
            });

            builder.Services.TryAddScoped<IAdministrativeAudit>(sp => new AdministrativeAuditService(
                sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<ILoggerFactory>(),
                sp.GetRequiredService<IAuthenticationContextAccessor>(), sp.GetRequiredService<IExecutionTenantScopes>(), sp.GetRequiredService<IUserNames>(),
                OperationsServiceTypes.OperationalConnection));

            builder.Services.TryAddScoped<IEscalationService>(sp =>
            {
                var lf = sp.GetRequiredService<ILoggerFactory>();
                return new EscalationService(
                    sp.GetRequiredService<IEscalationConfigurationProvider>(), sp.GetRequiredService<Fdw.Services.Outbound.IOutboundAddressPolicy>(),
                    sp.GetRequiredService<Fdw.Services.Outbound.IRecipientDomainPolicy>(), lf);
            });

            // The alerts escalation policies walk (FDW-3863): scoped, since the data gateway, the policies and the notification services are.
            builder.Services.TryAddSingleton(TimeProvider.System);
            builder.Services.TryAddScoped<IEscalationAlerts>(sp => new EscalationAlerts(
                new EscalationAlertStore(sp.GetRequiredService<IDataGatewayProvider>(), OperationsServiceTypes.OperationalConnection, sp.GetRequiredService<ILoggerFactory>().CreateLogger<EscalationAlertStore>()),
                sp.GetRequiredService<IEscalationService>(), sp.GetRequiredService<INotificationServiceProvider>(),
                sp.GetRequiredService<IEffectiveSettingsProvider>(), sp.GetRequiredService<IAuthenticationContextAccessor>(),
                sp.GetRequiredService<IExecutionTenantScopes>(), sp.GetRequiredService<ICacheChangeObserver>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger<EscalationAlerts>()));
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });

    }

}
