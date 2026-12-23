using System;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Commands;
using Fdw.Operations.Configuration;
using Fdw.Operations.Escalation;
using Fdw.Operations.Policies;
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
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Operations;

/// <summary>
/// Default operations service type. Registers execution tracking (IExecutionTracker),
/// escalation (IEscalationService, over the Alert policies of the policy domain, FDW-9493).
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(OperationsServiceTypes), "Default")]
public sealed class DefaultOperationsServiceType : OperationsServiceTypeBase
{
    /// <summary>
    /// The declared key of how many times the tracker writes a batch of an item's events before it refuses the batch, when other writers take its numbers first
    /// (FDW-9639). A whole number of at least 1; a host changes it with <c>ServiceTypeDefaults.Override(new DefaultOperationsServiceType(), ExecutionEventAttempts, n)</c>
    /// before Register.
    /// </summary>
    /// <remarks>Why here and not in <c>SettingDefinitions</c>: it is a declared tuning of this option, read once at registration, not a server setting row.</remarks>
    public const string ExecutionEventAttempts = "ExecutionEventAttempts";

    // The shipped value of each setting that widens what a caller reaches (FDW-8429, FDW-8194): off. A host changes one with
    // ServiceTypeDefaults.Override before Register, and a server setting row wins.
    private static readonly IReadOnlyDictionary<string, object> Defaults = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        [SettingDefinitions.GlobalWorkloadReachesEveryTenant] = false,
        [SettingDefinitions.GlobalRunReachesSystemTenant] = false,
        [SettingDefinitions.GlobalCallerReachesSystemTenant] = false,

        // Which tenant a person's manual trigger records its run in (FDW-8428): the person's own, as before the setting existed.
        [SettingDefinitions.ManualTriggerRecordsTenantOf] = "Caller",

        // How many times a batch of an item's events is written when other writers take its numbers first (FDW-9639).
        [ExecutionEventAttempts] = 3,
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
            "Execution tracking, escalation and evaluations")
    {
        // What a caller reaches among execution items is read from the server settings (FDW-8429).
        Requires<IServerSettingConfigurationProvider>(OperationsReachRegistrationLog.ServerSettingsNotRegistered);

        // Each evaluation type attaches its own implementation provider (EvaluationTypes, FDW-9499).
        Initialization((host, loggerFactory) =>
        {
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

            var eventAttempts = DeclaredSetting.Count(this, ExecutionEventAttempts, settingsLog);
            if (eventAttempts.IsFailure)
            {
                return eventAttempts.ToNewResult<IHostApplicationBuilder>();
            }

            builder.Services.TryAddSingleton<ExecutionTenantScopes>(sp => new ExecutionTenantScopes(
                sp.GetRequiredService<IServerSettingConfigurationProvider>(), sp.GetRequiredService<IAuthenticationContextAccessor>(), reachDefaults,
                sp.GetService<IUserTenantsHeld>(), sp.GetService<ILogger<ExecutionTenantScopes>>()));
            builder.Services.TryAddSingleton<IExecutionTenantScopes>(sp => sp.GetRequiredService<ExecutionTenantScopes>());
            builder.Services.TryAddSingleton<IExecutionReachFacts>(sp => sp.GetRequiredService<ExecutionTenantScopes>());
            builder.Services.TryAddSingleton<IManualTriggerTenants>(sp => new ManualTriggerTenants(
                sp.GetRequiredService<IExecutionReachFacts>(), sp.GetService<ILogger<ManualTriggerTenants>>()));

            // The Alert policies the escalation service reads are policies of the policy domain (FDW-9493): PolicyTypes registers their provider.


            // The evaluations (FDW-3936): the domain provider, the runner and the type of each evaluation are EvaluationTypes' (FDW-9499).
            builder.Services.TryAddSingleton<ICitedConfigurations, CitedConfigurations>();
            builder.Services.TryAddScoped<IEvaluationLinks>(sp => new EvaluationLinks(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), sp.GetRequiredService<IEvaluationConfigurationProvider>(),
                sp.GetRequiredService<ICitedConfigurations>(), OperationsServiceTypes.ConfigurationConnection, sp.GetRequiredService<ILoggerFactory>().CreateLogger<EvaluationLinks>()));
            builder.Services.TryAddScoped<IEvaluationNotifier>(sp => new EvaluationNotifier(
                sp.GetService<INotificationServiceProvider>(), sp.GetService<INotificationRuleConfigurationProvider>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger<EvaluationNotifier>()));

            RegisterTracker(builder.Services, eventAttempts.Value);

            builder.Services.TryAddScoped<IAdministrativeAudit>(sp => new AdministrativeAuditService(
                sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<ILoggerFactory>(),
                sp.GetRequiredService<IAuthenticationContextAccessor>(), sp.GetRequiredService<IExecutionTenantScopes>(), sp.GetRequiredService<IUserNames>(),
                sp.GetRequiredService<IHostPipelineRuns>().OperationalConnection));

            builder.Services.TryAddScoped<IEscalationService>(sp =>
            {
                var lf = sp.GetRequiredService<ILoggerFactory>();
                return new EscalationService(sp.GetRequiredService<IPolicyConfigurationProvider>(), lf);
            });

            // The alerts escalation policies walk (FDW-3863): scoped, since the data gateway, the policies and the notification services are.
            builder.Services.TryAddSingleton(TimeProvider.System);
            builder.Services.TryAddScoped<IEscalationAlerts>(sp => new EscalationAlerts(
                new EscalationAlertStore(sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<IHostPipelineRuns>().OperationalConnection, sp.GetRequiredService<ILoggerFactory>().CreateLogger<EscalationAlertStore>()),
                sp.GetRequiredService<IEscalationService>(), sp.GetRequiredService<INotificationServiceProvider>(),
                sp.GetRequiredService<IEffectiveSettingsProvider>(), sp.GetRequiredService<IAuthenticationContextAccessor>(),
                sp.GetRequiredService<IExecutionTenantScopes>(), sp.GetRequiredService<ICacheChangeObserver>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger<EscalationAlerts>()));
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });

    }

    private static void RegisterTracker(IServiceCollection services, int eventAttempts)
    {
        services.TryAddScoped(sp => new ExecutionTrackingService(
            sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IAuthenticationContextAccessor>(),
            sp.GetRequiredService<IExecutionTenantScopes>(), sp.GetRequiredService<IHostPipelineRuns>().OperationalConnection, eventAttempts,
            sp.GetService<INotificationServiceProvider>(), sp.GetService<INotificationRuleConfigurationProvider>(), OperationsServiceTypes.LatestRunsChunkSize));
        services.TryAddScoped<IExecutionTracker>(sp => sp.GetRequiredService<ExecutionTrackingService>());
        services.TryAddScoped<IExecutionItemTransactions>(sp => sp.GetRequiredService<ExecutionTrackingService>());
    }

}
