using Microsoft.Extensions.Logging;
using Fdw.Services.Data.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics.CodeAnalysis;
using Fdw.Abstractions;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Buffering;
using Fdw.ServiceTypes;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Abstractions.Configuration;
using Fdw.Services.Etl.Projects.Execution;
using Fdw.Services.Etl.Projects.Policy;
using Fdw.Services.Etl.Projects.Providers;
using Fdw.Services.Etl.Projects.Validation;
using Fdw.Services.Etl.Projects.Writers;
using Fdw.Services.Pipelines;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Projects.Registration;

/// <summary>
/// The orchestration member of the pipeline-service domain: policy, validation, the node provider
/// and writer, and the execution infrastructure that runs a project's nodes.
/// </summary>
/// <remarks>
/// These registrations were previously three public static helpers on <c>OrchestrationTypes</c>
/// with no caller inside the framework, so every host had to invoke them from its own
/// <c>Program.cs</c> — the arrangement this option removes. The bodies move here unchanged in
/// substance; what changes is that the module initializer collects them, so a host that references
/// this package gets the domain without naming any of it.
///
/// Why it joins <see cref="PipelineServiceTypes"/> rather than a collection of its own: there is
/// one way to orchestrate, so a dedicated collection would carry exactly one member forever and
/// buy nothing that dispatch by name is for. Orchestration composes pipelines, which is why the
/// option is declared here — this assembly can name both the pipeline collection below it and the
/// orchestration types it registers, and a collection in the pipeline package could name neither.
/// </remarks>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PipelineServiceTypes), "Orchestration")]
public sealed class DefaultOrchestrationServiceType : PipelineServiceTypeBase
{
    /// <summary>
    /// The key of how many node records of an orchestration run wait to be written before the run waits for room (FDW-9639); at least 1: the capacity of the
    /// run's generated <c>BufferedOrchestrationNodeRecords</c>, whose full-queue rule is Wait. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new DefaultOrchestrationServiceType(), NodeRecordQueueCapacity, n)</c> before Register.
    /// </summary>
    public const string NodeRecordQueueCapacity = "NodeRecordQueueCapacity";

    /// <summary>
    /// The key of how long, in seconds, the end of an orchestration run waits for its node records to be written (FDW-9639); at least 1: the drain limit of the
    /// run's <c>BufferedOrchestrationNodeRecords</c>. When it passes, one coded message (BUFFER-119639) says how many were not written. Declared below; a host
    /// changes it with <c>ServiceTypeDefaults.Override(new DefaultOrchestrationServiceType(), NodeRecordDrainSeconds, n)</c> before Register.
    /// </summary>
    public const string NodeRecordDrainSeconds = "NodeRecordDrainSeconds";

    private IReadOnlyDictionary<string, object>? _declaredDefaults;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultOrchestrationServiceType"/> class.
    /// </summary>
    public DefaultOrchestrationServiceType()
        : base(
            "Orchestration",
            "Pipelines:Orchestration",
            "Default Orchestration",
            "Project/Stage/Step orchestration: policy, validation, node provider and execution")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<ServerPolicyDefaultConfigurationProvider>();
        AttachesAtStart<OrchestrationNodeConfigurationProvider>();

        Registration((builder, loggerFactory) =>
        {
            // The read side of the nodes (the providers and the project memberships) is registered by the helper the read-side option also uses, so a host that runs both gets one of each (FDW-4449).
            OrchestrationNodeReadRegistration.Register(builder.Services);

            // The server's policy defaults: configuration in the host's server config, one ServerPolicyDefault domain row
            // naming its implementation row, read through this provider by whatever needs them (FDW-3580).
            builder.Services.TryAddSingleton<IServerPolicyDefaultImplementationConfigurationProvider>(sp => new ServerPolicyDefaultImplementationConfigurationProvider(sp.GetRequiredService<ILogger<ServerPolicyDefaultImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), ServerConnection.Name, "pipe", "ServerPolicyDefaultConfiguration"));
            builder.Services.TryAddSingleton<ServerPolicyDefaultConfigurationProvider>(sp =>
            {
                var domain = new ServerPolicyDefaultConfigurationProvider(
                    sp.GetRequiredService<ILogger<ServerPolicyDefaultConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), ServerConnection.Name, "pipe", "ServerPolicyDefault");
                domain.Register("ServerPolicyDefault", sp.GetRequiredService<IServerPolicyDefaultImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IServerPolicyDefaultConfigurationProvider>(sp => sp.GetRequiredService<ServerPolicyDefaultConfigurationProvider>());

            var services = builder.Services;

            // Policy implementations.
            services.TryAddSingleton<IPolicyElevationValidator, PolicyElevationValidator>();
            services.TryAddSingleton<IEffectivePolicyResolver, EffectivePolicyResolver>();

            // Node provider (canonical, single-table).

            // Validators: singletons (FDW-4640). They build their rules once, keep no per-call state and read the server defaults provider, itself a singleton, on every validation;
            // the singleton writer takes one for the life of the process, so a transient registration only hid that.
            services.TryAddSingleton<IValidator<OrchestrationNodeImplementationConfiguration>>(sp =>
                new OrchestrationNodeConfigurationValidator(
                    sp.GetRequiredService<IServerPolicyDefaultConfigurationProvider>()));

            services.TryAddSingleton<IValidator<ProjectConfiguration>>(sp =>
                new ProjectConfigurationValidator(
                    sp.GetRequiredService<IServerPolicyDefaultConfigurationProvider>()));

            // Writer.
            services.TryAddSingleton<OrchestrationNodeConfigurationWriter>();

            // Execution infrastructure.
            services.TryAddSingleton<OrchestrationNodeExecutionQueue>();
            services.TryAddSingleton<ProjectExecutionQueue>();

            var queue = Fdw.Services.Etl.PipelineExecutionRegistration.RegisterPipelineExecutionQueue(services, loggerFactory);
            if (!queue.IsSuccess)
                return queue.PassUp<IHostApplicationBuilder>();

            services.TryAddSingleton<IExecutionCompletionSignaler, ExecutionCompletionSignaler>();
            // The node records of an orchestration run (FDW-9639): a writer of the run (BufferScopes.Run), drained by the orchestrator before it tells anyone the
            // run ended and by the background service before the run's scope ends. Why Wait: a lost node record leaves a node Running for ever, so a run that finds
            // the queue full waits for room.
            var nodeRecords = BufferedWriterDefaults.Resolve(
                this, nameof(IOrchestrationNodeRecords), FullQueueRules.Wait, NodeRecordQueueCapacity, NodeRecordDrainSeconds,
                (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultOrchestrationServiceType>());
            if (!nodeRecords.HasSucceeded(out var nodeRecordsValue) || nodeRecordsValue is not { } nodeRecordOptions)
                return nodeRecords.PassUp<IHostApplicationBuilder>();
            if (!services.Any(descriptor => descriptor.ServiceType == typeof(IOrchestrationNodeRecords)))
            {
                BufferedOrchestrationNodeRecords.Register(services, BufferScopes.Run, nodeRecordOptions, provider => new OrchestrationNodeRecords(
                    provider.GetRequiredService<Fdw.Operations.Abstractions.Execution.IExecutionTracker>(), provider.GetService<ILogger<OrchestrationNodeRecords>>()));
            }

            services.TryAddScoped<IOrchestrationNodeOrchestrator, OrchestrationNodeOrchestrator>();
            services.AddHostedService<OrchestrationNodeOrchestratorBackgroundService>();

            // Execution status reader.
            services.TryAddScoped<IProjectExecutionStatusReader, ProjectExecutionStatusReader>();

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

        Initialization((host, loggerFactory) =>
        {
            var services = host.Services;

            _ = services.GetRequiredService<IServerPolicyDefaultConfigurationProvider>();
            _ = services.GetRequiredService<IPolicyElevationValidator>();
            _ = services.GetRequiredService<IEffectivePolicyResolver>();
            _ = services.GetRequiredService<IOrchestrationNodeConfigurationProvider>();
            _ = services.GetRequiredService<OrchestrationNodeConfigurationWriter>();
            _ = services.GetRequiredService<OrchestrationNodeExecutionQueue>();

            using var scope = services.CreateScope();
            _ = scope.ServiceProvider.GetRequiredService<IProjectExecutionStatusReader>();

            return Result<IHost>.Succeeded(host);
        });
    }

    /// <inheritdoc />
    /// <remarks>At most 64 node records of an orchestration run wait to be written, and its end waits at most 30 seconds for them (FDW-9639).</remarks>
    public override IReadOnlyDictionary<string, object> DeclaredDefaults
        => _declaredDefaults ??= ServiceTypeDefaults.With(base.DeclaredDefaults, (NodeRecordQueueCapacity, 64), (NodeRecordDrainSeconds, 30));
}
