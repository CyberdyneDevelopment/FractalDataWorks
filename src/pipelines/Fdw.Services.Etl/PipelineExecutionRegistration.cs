using System;
using System.Linq;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Buffering;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.AnswerRequests;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Answering;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Results;
using Fdw.Services.Pipelines.Logging;

namespace Fdw.Services.Etl;

/// <summary>
/// The ETL execution services a pipeline type and an orchestration node register (FDW-6244): the run queue and what runs, records, holds and stops runs,
/// and the execution-inspection services the test-mode endpoints take. Formerly members of <c>EtlPipelineTypes</c>, which this release removes.
/// </summary>
/// <remarks>
/// Why a static registration class and not members of a pipeline type base: the graph pipeline type's Registration and the orchestration node's both call
/// it, and neither is the other. It sits in the package that owns the registered types, as <c>OrchestrationNodeReadRegistration</c> does; it names the ETL
/// execution types, which <c>PipelineTypes</c> cannot see. Every method is idempotent, so the callers may call it in any order.
/// </remarks>
public static class PipelineExecutionRegistration
{
    /// <summary>
    /// Registers the pipeline execution queue (<see cref="IPipelineExecutionQueue"/>), its background consumer
    /// (<see cref="PipelineExecutionBackgroundService"/>) and the services that run, hold, record and stop runs.
    /// </summary>
    /// <remarks>
    /// The orchestrator (Fdw.Services.Etl.Projects) takes IPipelineExecutionQueue as a hard constructor dependency to dispatch leaf-node runs, so every host
    /// that registers a graph pipeline type or the orchestration gets a working queue. The Pipeline domain registers the run contract (<c>IPipelineRuns</c>)
    /// itself; this registers its Queued runner and the run starter over it. Which run services the host carries out is what its PipelineRuns row states, which
    /// the Host domain read and registered as <see cref="IHostPipelineRuns"/> before this runs.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="loggerFactory">The logger factory the failure is logged through.</param>
    /// <returns>A failure when the host's pipeline runs were not registered; success otherwise.</returns>
    [ReturnsResultCodes(61170)]
    public static Result RegisterPipelineExecutionQueue(IServiceCollection services, ILoggerFactory? loggerFactory = null)
    {
        if (RegisteredHostPipelineRuns.Of(services) is not { } runs)
            return Failure.From(PipelineTypesLog<PipelineExecutionQueue>.HostPipelineRunsNotRegistered(
                (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger(typeof(PipelineExecutionRegistration)).ForOwner<PipelineExecutionQueue>()));

        // The requests of the runs that wait for approval (FDW-1937), kept beside the queue they would have entered.
        services.TryAddSingleton<IPipelineRunHolds, PipelineRunHolds>();

        if (services.Any(d => d.ServiceType == typeof(IPipelineExecutionQueue)))
            return Result.Succeeded();

        // Why only a host whose row says it carries out runs hosts the services that run pipelines (FDW-3975): the ETL host's row says so. A host that only sends runs
        // to it, the scheduler, states that it carries out none: it has no queue to consume, no stored requests to take up again (a second host taking up the ETL host's
        // runs would run them twice) and no alerts to time.
        var hostsAtOnceRuns = runs.HostsAtOnceRuns;

        // Why a host that names its store may still take up no queued runs: an interactive host (an API serving chat turns) carries out at-once runs beside the ETL
        // host, and taking up the ETL host's queued runs, its escalations and its sweeps as well would run them twice. Its row says so (HostsQueuedRuns).
        var hostsQueuedRuns = runs.HostsQueuedRuns;

        // The numbers of the durable claim are read when the host starts (FDW-9102), by a hosted service registered ahead of every service that claims, so it starts first: hosted services start
        // in the order they are registered, and the stored runs the executor takes up at start are claimed.
        services.TryAddSingleton<PipelineRunClaimSettingsHolder>();
        services.AddHostedService(provider => provider.GetRequiredService<PipelineRunClaimSettingsHolder>());

        // What the host keeps of each run it accepts, so a restart can take the runs that were held or waiting up again (FDW-3216). The queue takes the
        // request of every run it accepts into it.
        services.TryAddSingleton<IPipelineRunRequestStore, PipelineRunRequestStore>();
        services.TryAddSingleton<IPipelineTriggerKeys, PipelineTriggerKeys>();
        RegisterRunAcceptance(services);

        // The evaluations on waiting runs (FDW-3161, FDW-3975): one monitor is the observer the scheduler tells, the check a trigger asks before it takes a run (the gate asks
        // the evaluator which HoldNewRuns rules hold), and the loop that has the evaluator judge the evaluations attached to pipelines, schedules and the server.
        services.TryAddSingleton<IWaitEvaluationSource, WaitEvaluationSource>();
        services.TryAddScoped<IWaitEvaluationStore, WaitEvaluationStore>();
        services.TryAddScoped<IPipelineFailureConfigurations, PipelineFailureConfigurations>();
        services.TryAddScoped<IPipelineRunHistory, PipelineRunHistory>();
        services.TryAddScoped<IPipelineDisableRecord, PipelineDisableRecord>();
        services.TryAddScoped<IPipelineDisabler, PipelineDisabler>();
        services.TryAddScoped<PipelineFailureReporter>();
        services.TryAddSingleton<WaitHoldGate>();
        services.TryAddSingleton<WaitEvaluationReporter>();
        services.TryAddSingleton<WaitEvaluationMonitor>();
        services.TryAddSingleton<IPipelineWaitObserver>(provider => provider.GetRequiredService<WaitEvaluationMonitor>());
        services.TryAddSingleton<IPipelineRunStopCheck>(provider => provider.GetRequiredService<WaitEvaluationMonitor>());
        if (hostsQueuedRuns)
        {
            services.AddHostedService(provider => provider.GetRequiredService<WaitEvaluationMonitor>());
        }

        // The number of triggers the queue holds is a setting (FDW-3155), read when the host starts: the executor opens the queue in its StartAsync (FDW-9102), so a queue is closed until then.
        services.AddSingleton(PipelineExecutionQueue.Create);
        services.TryAddSingleton<PipelineRunScheduler>();

        // What runs one stored request through the engine: the queued executor calls it for a run that has taken its place, and the AtOnce runner for a run that starts at once (FDW-6631).
        services.TryAddSingleton<PipelineRequestProcessor>();
        services.TryAddSingleton<IPipelineRequestProcessor>(provider => provider.GetRequiredService<PipelineRequestProcessor>());

        // What the live view reads: the components of the runs in flight (FDW-3382).
        services.TryAddSingleton<RunningFlows>();

        // What the host holds of each run it has queued, so cancelling, pausing and resuming an execution reaches the run (FDW-2950).
        services.TryAddSingleton<PipelineRunControl>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Fdw.Operations.Abstractions.Execution.IExecutionRunHolder, PipelineRunControl>(
            provider => provider.GetRequiredService<PipelineRunControl>()));
        services.TryAddSingleton<Fdw.Operations.Abstractions.Execution.IExecutionRunControl, Fdw.Operations.Execution.ExecutionRunControl>();

        // How the StopRun escalation of an evaluation stops a run this host holds (FDW-3865).
        services.TryAddSingleton<Fdw.Operations.Abstractions.Evaluations.IRunStopper>(
            provider => new EvaluationRunStopper(provider.GetRequiredService<PipelineRunControl>()));
        services.AddSingleton<IPipelineExecutionQueue>(provider => provider.GetRequiredService<PipelineExecutionQueue>());

        // How long a stopping host lets the runs in flight finish is a setting (FDW-3786), read as the host starts (FDW-9091); the host's shutdown timeout
        // follows it, since the default of the generic host (30 seconds) would end the host before the runs have had their time.
        services.AddSingleton(PipelineStopGrace.Create);
        services.AddHostedService(provider => provider.GetRequiredService<PipelineStopGrace>());
        if (hostsQueuedRuns)
            services.AddHostedService<PipelineExecutionBackgroundService>();
        if (hostsAtOnceRuns)
            services.AddHostedService(provider => provider.GetRequiredService<PipelineAtOnceRuns>());
        if (hostsQueuedRuns)
            services.AddHostedService<PipelineComponentsPublisher>();

        // The timer that sends the levels of open escalation alerts as they fall due (FDW-3863). Only the host that runs pipelines runs it: the alerts are opened by evaluations
        // judged there, and a host that serves requests only has no use for a timer.
        services.TryAddSingleton(TimeProvider.System);
        if (hostsQueuedRuns)
            RegisterTimers(services);

        RegisterRunStarter(services);

        RegisterRunServices(services);

        // What a run's row states about where the run came from (FDW-6519): the host's application name and the slot of the one reader of the slot file.
        services.TryAddSingleton<IPipelineRunOrigins, PipelineRunOrigins>();

        RegisterRunClaims(services, runs);

        // The runner of the Queued run mode (FDW-6131), beside the queue it feeds. Registered by implementation type, so a second registration is a no-op.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPipelineRunner, QueuedPipelineRunner>());

        // The runner of the AtOnce run mode (FDW-6141), in this assembly because the Interactive type which runs AtOnce is: a type and the runner of its run mode are never
        // separated by a package boundary, or a host that runs pipelines would be refused at start for a run mode nothing carries out. The host-wide holder of its runs is a
        // hosted service of a host that runs pipelines, so the host's stop reaches the runs and waits for them.
        services.TryAddSingleton<PipelineAtOnceRuns>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPipelineRunner, AtOnceRunner>());

        // The row-flow engine (FDW-1386). It holds no per-run state, so one executor serves every run.
        services.TryAddSingleton<Fdw.Services.Etl.Abstractions.Flow.IFlowExecutor, Fdw.Services.Etl.Flow.FlowExecutor>();
        return Result.Succeeded();
    }

    /// <summary>
    /// Registers the writers of a run's records (FDW-9639), once: the run's records (its move to Running, its failure kind, its metrics row and Complete) and its
    /// failure report, each a generated buffered writer of the run (<see cref="BufferScopes.Run"/>) over its inner writer in the run's DI scope. The run's owner,
    /// <see cref="PipelineRequestProcessor"/>, drains them before anything at the run's end reads what they wrote.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="records">The options of the run's records writer, which the graph pipeline type declares.</param>
    /// <param name="reports">The options of the run's failure report writer, which the graph pipeline type declares.</param>
    internal static void RegisterRunRecords(IServiceCollection services, BufferedWriterOptions records, BufferedWriterOptions reports)
    {
        if (services.Any(d => d.ServiceType == typeof(IPipelineRunRecords)))
            return;

        BufferedPipelineRunRecords.Register(services, BufferScopes.Run, records, provider => new PipelineRunRecords(
            provider.GetRequiredService<Fdw.Operations.Abstractions.Execution.IExecutionTracker>(),
            provider.GetRequiredService<IDataGatewayProvider>(),
            provider.GetRequiredService<IHostPipelineRuns>(),
            provider.GetService<ILogger<PipelineRunRecords>>()));
        BufferedPipelineFailureReports.Register(services, BufferScopes.Run, reports, provider => new PipelineFailureReports(
            provider.GetRequiredService<PipelineFailureReporter>()));
    }

    private static void RegisterRunAcceptance(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<PipelineRunsInHand>();
        services.TryAddScoped<IPipelineRunAcceptance, PipelineRunAcceptance>();
    }

    // The timers of the one host that carries out the queued runs, in a method of its own for the same reason as the starter.
    private static void RegisterTimers(IServiceCollection services)
    {
        services.AddHostedService<Fdw.Operations.Escalation.EscalationBackgroundService>();

        // The sweep that judges the pipelines ExecutionMonitor evaluations watch (FDW-9502): a run that never starts or never ends raises no event, so only a timer sees it.
        // Its interval is the ExecutionMonitor type's SweepSeconds, which the type registers.
        services.AddHostedService<ExecutionMonitorRunSweep>();

        // The clean-up of ended run grants: one copy of the host removes them, for every tenant.
        services.AddHostedService<RunGrantSweep>();
    }

    // The starter, in a method of its own so the registration of the queue stays within the method length the build allows.
    private static void RegisterRunStarter(IServiceCollection services)
    {
        // A pipeline that starts another and an orchestration node that dispatches its members both start runs through the starter (FDW-1381).
        // Why a factory over IPipelineRuns (FDW-6131): the starter is the run contract's IPipelineRunStarter face, so a run a run starts is handed to the
        // runner of the started pipeline type's run mode like every other start. The starter's other constructor queues every run and is not the host's.
        // The holder of the limits of the runs carried out at once (FDW-6701) is registered below for every host, so a run an at-once run starts is made at once under what is left of
        // its limits.
        services.TryAddScoped<IPipelineRunStarter>(provider => new PipelineRunStarter(
            provider.GetRequiredService<IPipelineRuns>(),
            provider.GetRequiredService<IPipelineConfigurationProvider>(),
            provider.GetRequiredService<PipelineAtOnceRuns>(),
            provider.GetService<ILogger<PipelineRunStarter>>(),
            provider.GetService<IPipelineOffers>(),
            provider.GetService<IPipelineRunOutputs>(),
            provider.GetService<IPipelineRunStartJudgment>()));
    }

    // What a run is given by the stories of the on-request pipelines, in a method of their own so the registration of the queue stays within the method length the build allows: the offers
    // (FDW-6135), the stored grants (FDW-6144), the outputs (FDW-6136), who a schedule acts as (FDW-6144), the pieces a run gives its person (FDW-6140) and the claims of steps (FDW-6139).
    private static void RegisterRunServices(IServiceCollection services)
    {
        services.TryAddScoped<RunTenantReach>();

        // The pipelines a tenant and a person are offered (FDW-6135), the pipeline's own configuration read and written through the platform's configuration gateway: the one
        // service answers the starter's reads and the routes that list, add and remove offers.
        services.TryAddScoped<PipelineOffers>();
        services.TryAddScoped<IPipelineOffers>(provider => provider.GetRequiredService<PipelineOffers>());
        services.TryAddScoped<IPipelineOfferService>(provider => provider.GetRequiredService<PipelineOffers>());

        // The stored grants of runs (FDW-6144): what runs may do as a person while they are away, and until when; a schedule and an answer request store a grant's id.
        services.TryAddScoped<IRunGrants, RunGrants>();
        services.TryAddScoped<RunGrantCleanup>();
        // What a started pipeline reaches (FDW-8530): the one judgment of a run's roles against the data sets, data stores and connections a pipeline uses, and against the owners of what it
        // writes (FDW-8482), asked of every start: a person's, a schedule's, a webhook's and a run's own.
        services.TryAddScoped(provider => new PipelineRunAuthority(
            provider.GetRequiredService<IRoleGrants>(),
            provider.GetRequiredService<IDataSetConfigurationProvider>(),
            provider.GetRequiredService<IConnectionConfigurationProvider>(),
            provider.GetRequiredService<IDataStoreProvider>(),
            provider.GetRequiredService<IUnrecordedContainerJudgment>(),
            provider.GetRequiredService<IDataSetNestingCheck>(),
            provider.GetRequiredService<IDataStoreRunWrites>(),
            provider.GetRequiredService<ITenantProvider>(),
            provider.GetRequiredService<IAuthenticationContextAccessor>()));
        services.TryAddScoped<IPipelineRunStartJudgment>(provider => new PipelineRunStartJudgment(
            provider.GetRequiredService<PipelineRunAuthority>(), provider.GetService<ILogger<PipelineRunStartJudgment>>()));
        // The answer requests of runs (FDW-6142): a run keeps one for the person it acts as and ends, and the person's answer starts the continuation once. The policy that says which calls need
        // the person, which a stored grant covers and how long a request lasts is configuration, read through the platform's configuration gateway.
        services.TryAddScoped<IAnswerRequests, AnswerRequests>();
        services.TryAddScoped<IAnswerPolicies, AnswerPolicies>();
        // What a run gave back (FDW-6136): the outputs its pipeline declares, written when it ends and read by the pipeline that started it and waited.
        services.TryAddScoped<IPipelineRunOutputs, PipelineRunOutputs>();

        // Who a schedule's fire acts as (FDW-6144): the person the schedule's stored grant names, judged as a run that starts is.
        services.TryAddScoped<IScheduleRunAs, ScheduleRunAs>();
        // Who a start that names a stored grant acts as: the person the grant names, judged as a schedule's fire is, for a run started with no signed-in caller and no schedule.
        services.TryAddScoped<IGrantedRunPerson, GrantedRunPerson>();
        // The pieces a run gives the person it is for (FDW-6140): kept in order with a sequence a client resumes from, read by that person only (and the audience the host registers).
        // On a host that registers IRunPieceFailures they are written in the background while the run's steps go on.
        services.TryAddSingleton<RunStreamSweeps>();
        services.TryAddSingleton<RunPieceQueues>();
        services.TryAddScoped<RunStream>();
        services.TryAddScoped<IRunStream>(provider => new QueuedRunStream(
            provider.GetRequiredService<RunStream>(),
            provider.GetRequiredService<RunPieceQueues>(),
            provider.GetService<IRunPieceFailures>(),
            provider.GetService<ILogger<QueuedRunStream>>()));

        // The claims of the steps that act outside the run (FDW-6139): a step is claimed before it acts, so a restart, a retry or a repeated answer does not make it act twice.
        services.TryAddScoped<IPipelineStepClaims, PipelineStepClaims>();
    }

    private static PipelineRunClaimService ClaimServiceOf(IServiceProvider provider, IHostPipelineRuns runs) => new(
        provider.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices),
        runs.OperationalConnection,
        provider.GetRequiredService<PipelineRunClaimSettingsHolder>(),
        provider.GetRequiredService<RunTenantReach>(),
        provider.GetService<ILogger<PipelineRunClaimService>>(),
        provider.GetService<IPipelineLapsedClaims>());

    // The durable claim of runs and the hold on a key, in a method of their own so the registration of the queue stays within the method length the build allows.
    private static void RegisterRunClaims(IServiceCollection services, IHostPipelineRuns runs)
    {
        // The durable claim of runs (FDW-6629): the three OpsDb procedures called through the data gateway, with the four settings. A host that runs pipelines judges them when it
        // starts (FDW-6939), so a setting that is not usable stops the host at start. They are read once, when the host starts, by the holder (FDW-9102): a singleton factory cannot await the
        // read, and the holder starts ahead of the services that use the numbers. Every host that registers the claims reads them, the ones that run no pipelines included, since the key
        // hold routes read them too.
        // No registration hands out the numbers themselves: a factory that reads the holder's Settings when the container resolves it fails when a route's endpoint is built while the host maps its
        // routes, before the hosted service has read the settings at start (hs876, FDW-9172). A service takes the holder and reads Settings when it is used.
        services.TryAddScoped<RunTenantReach>();
        services.TryAddScoped<IPipelineKeyHolds>(provider => new PipelineKeyHoldService(
            provider.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices),
            runs.OperationalConnection,
            provider.GetRequiredService<PipelineRunClaimSettingsHolder>(),
            provider.GetRequiredService<RunTenantReach>(),
            provider.GetService<ILogger<PipelineKeyHoldService>>()));
        services.TryAddScoped<IPipelineRunClaimService>(provider => ClaimServiceOf(provider, runs));
        services.TryAddScoped<IPipelineRunClaimReader>(provider => ClaimServiceOf(provider, runs));

        // What the run code claims before a run starts, for both run modes (FDW-6939); scoped, because it reads through the run's own scope.
        services.TryAddScoped(provider => new PipelineRunClaiming(
            provider.GetRequiredService<IPipelineConfigurationProvider>(),
            provider.GetRequiredService<IEffectiveSettingsProvider>(),
            provider.GetRequiredService<IPipelineRunClaimService>(),
            provider.GetRequiredService<PipelineRunClaimSettingsHolder>(),
            provider.GetRequiredService<IHostEnvironment>(),
            provider.GetRequiredService<ISlotRole>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<PipelineRunClaiming>>(),
            provider.GetService<PipelineRunScheduler>()));

        // What ends the runs carried out at once whose claim lapsed (FDW-6986): the claim service gives it every lapsed claim a procedure answers, and a host that runs pipelines sweeps for the rest.
        services.TryAddSingleton<IHalfDoneRunRecords, PipelineHalfDoneRunRecords>();
        services.TryAddSingleton<IHalfDonePipelines, PipelineHalfDonePipelines>();
        services.TryAddSingleton<PipelineAtOnceRecovery>();
        services.TryAddSingleton<IPipelineLapsedClaims>(provider => provider.GetRequiredService<PipelineAtOnceRecovery>());
        if (runs.HostsAtOnceRuns)
        {
            services.AddHostedService<PipelineAtOnceRecoveryService>();

            // After the executor, which marks the runs it took up at start as in hand.
            services.TryAddSingleton<PipelineStoredRunStarter>();
            services.AddHostedService<PipelineStoredRunStartService>();
        }
    }

    /// <summary>
    /// Registers the execution-inspection services the test-mode endpoints take (InspectEdgeEndpoint, StepExecutionEndpoint, ResumeTestExecutionEndpoint),
    /// and the calculations a query filter names for its values (FDW-2333).
    /// </summary>
    /// <remarks>
    /// They belong to the ETL execution a graph pipeline runs on, not to one pipeline type's row, and have no implementation of their own.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    public static void RegisterAdditionalServices(IServiceCollection services)
    {
        services.TryAddSingleton<IPipelineExecutionInspector, PipelineExecutionInspector>();
        services.TryAddSingleton<IPipelineTestController, PipelineTestController>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IFilterCalculations, BuiltFilterCalculations>();
    }
}
