using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Messages;
using Fdw.Operations;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Buffering;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.AnswerRequests;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs.Building;
using Fdw.Services.Etl.Graphs.Logging;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.EtlGateway;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Etl.Content;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Services.Settings;
using Fdw.ServiceTypes;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.DependencyInjection;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Etl.Rights;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// The base of a graph pipeline type (FDW-6244): an implementation of the Pipeline domain whose pipelines are graphs (components wired by named input and
/// output nodes) built from a <see cref="GraphPipelineConfiguration"/> over <c>pipe.GraphPipelineConfiguration</c> and run by the row-flow engine; a run
/// takes a <typeparamref name="TIn"/> and answers with a <typeparamref name="TOut"/>.
/// </summary>
/// <typeparam name="TIn">What a run of a pipeline of this type takes.</typeparam>
/// <typeparam name="TOut">What a run of a pipeline of this type answers with.</typeparam>
/// <remarks>
/// <para>
/// It sets no phase. It holds the phase bodies as static methods (<see cref="GraphRegistration"/>, <see cref="GraphInitialization"/>), so every graph
/// pipeline type closing it registers the same things: the graph pipeline factory and
/// provider, the graph configuration provider (registered into the Pipeline domain's provider at Initialize under the option's name), the queue, run
/// control, executor and hosted services (<see cref="PipelineExecutionRegistration.RegisterPipelineExecutionQueue"/>), the inspection services
/// (<see cref="PipelineExecutionRegistration.RegisterAdditionalServices"/>), the readers of a data set's writers, and the domain's provider of ETL
/// pipelines, which each graph pipeline type registers its provider into under its name. A closing type passes its name, description and run mode to the
/// constructor and sets its own phases, each body one call: <c>GraphRegistration(this, builder, loggerFactory)</c> and <c>GraphInitialization(this, host,
/// loggerFactory)</c>. Why the
/// closing sets them and not this base (STC002): only the declared service type sets a phase func, so the option that carries <c>[Implementation]</c> owns
/// its phases and shows at one site what they run.
/// </para>
/// <para>
/// Every closing reads its rows from the one graph row container, <see cref="ContainerName"/>: the row type is fixed by this base, so the container is
/// too, and the graph configuration provider registered once serves every closing under its own name. A container per closing would be read through the
/// first closing's provider.
/// </para>
/// <para>
/// <c>GraphPipelineType</c> closes it over the ETL run (<see cref="PipelineExecutionOptions"/> in, <see cref="IEtlPipelineExecutionResult"/> out), as
/// <see cref="IEtlPipeline"/> closes <see cref="IPipeline{TIn, TOut}"/>.
/// </para>
/// </remarks>
public abstract class GraphPipelineTypeBase<TIn, TOut>
    : PipelineTypeBase<IPipeline<TIn, TOut>, IServiceFactory<IPipeline<TIn, TOut>, GraphPipelineConfiguration>, GraphPipelineConfiguration>, IGraphPipelineType
    where TOut : notnull
{
    /// <summary>
    /// The key of how often, in seconds, a destination writes the rows it has committed to the run's record (FDW-4957); 0 writes after every
    /// commit. Declared below; a host changes it with <c>ServiceTypeDefaults.Override(new GraphPipelineType(), CommittedReportSeconds, n)</c>
    /// before Register, and the setting <c>PipelineCommittedReportSeconds</c> states it for an installation.
    /// </summary>
    public const string CommittedReportSeconds = "CommittedReportSeconds";

    /// <inheritdoc />
    /// <remarks>A graph pipeline with no components is abstract (FDW-8724): it states what it reads and writes and has no steps to run.</remarks>
    public override bool IsAbstract(IPipelineImplementationConfiguration pipeline) => pipeline is IGraphPipelineConfiguration { Components.Count: 0 };

    /// <inheritdoc />
    /// <remarks>A graph pipeline type takes every component but a maintenance step (FDW-10371); a type that takes other components overrides this.</remarks>
    public virtual bool Admits(IComponentType componentType) => componentType is not IMaintenanceComponentType;

    /// <summary>
    /// The key of how many unmatched keys an update or delete destination's report carries (FDW-4988); 0 carries none, only the count, because keys are values
    /// and may be private. Declared below; a host changes it with <c>ServiceTypeDefaults.Override(new GraphPipelineType(), UnmatchedKeySample, n)</c> before
    /// Register, and the setting <c>PipelineUnmatchedKeySample</c> states it for an installation.
    /// </summary>
    public const string UnmatchedKeySample = "UnmatchedKeySample";

    /// <summary>
    /// The key of how long, in seconds, the end of a run waits for its component figures to be judged against evaluations (FDW-7424); at least 1. When it passes,
    /// the figures not yet judged are dropped and one coded message says how many. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), EvaluationDrainSeconds, n)</c> before Register.
    /// </summary>
    public const string EvaluationDrainSeconds = "EvaluationDrainSeconds";

    /// <summary>
    /// The key of how many step records of a run wait to be written to its execution before a step that reports one waits for room (FDW-9639); at least 1:
    /// the capacity of the run's generated <see cref="BufferedFlowReporter"/>, whose full-queue rule is Wait, so no record is dropped or put out of order. This
    /// option owns the writer, so the key is declared here. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), ReportQueueCapacity, n)</c> before Register.
    /// </summary>
    public const string ReportQueueCapacity = "ReportQueueCapacity";

    /// <summary>
    /// The key of how often, in seconds, an ETL host reads the pipeline run limits again for the tenants whose runs wait or run (FDW-9639); at least 1. A raised or
    /// lowered MaxConcurrentPipelineRunsPerServer or MaxConcurrentPipelineRunsPerTenant reaches the runs already waiting within this time, with no restart: the reads go
    /// through the settings provider, whose cached rows a write of a setting drops in every process. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), RunLimitRefreshSeconds, n)</c> before Register.
    /// </summary>
    public const string RunLimitRefreshSeconds = "RunLimitRefreshSeconds";

    /// <summary>
    /// The key of how long, in seconds, the end of a run waits for its step records to be written to its execution (FDW-9639); at least 1: the drain limit of
    /// the run's <see cref="BufferedFlowReporter"/>. When it passes, one coded message (BUFFER-119639) says how many were not written and the run ends with its
    /// own result. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), ReportDrainSeconds, n)</c> before Register.
    /// </summary>
    public const string ReportDrainSeconds = "ReportDrainSeconds";

    /// <summary>
    /// The key of how many records of a run (its move to Running, its failure kind, its end) wait to be written before the run waits for room (FDW-9639); at
    /// least 1: the capacity of the run's generated <c>BufferedPipelineRunRecords</c>, whose full-queue rule is Wait, so no record of a run is dropped or put out
    /// of order. This option owns the writer, so the key is declared here. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), RunRecordQueueCapacity, n)</c> before Register.
    /// </summary>
    public const string RunRecordQueueCapacity = "RunRecordQueueCapacity";

    /// <summary>
    /// The key of how long, in seconds, a run waits for its records to be written before its end reads them (FDW-9639); at least 1: the drain limit of the run's
    /// <c>BufferedPipelineRunRecords</c>. When it passes, one coded message (BUFFER-119639) says how many were not written. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), RunRecordDrainSeconds, n)</c> before Register.
    /// </summary>
    public const string RunRecordDrainSeconds = "RunRecordDrainSeconds";

    /// <summary>
    /// The key of how many failure reports of a run wait to be judged before the run waits for room (FDW-9639); at least 1: the capacity of the run's generated
    /// <c>BufferedPipelineFailureReports</c>, whose full-queue rule is Wait. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), FailureReportQueueCapacity, n)</c> before Register.
    /// </summary>
    public const string FailureReportQueueCapacity = "FailureReportQueueCapacity";

    /// <summary>
    /// The key of how long, in seconds, the end of a run waits for its failure report to be judged against the pipeline's evaluations (FDW-9639); at least 1:
    /// the drain limit of the run's <c>BufferedPipelineFailureReports</c>. Declared below; a host changes it with
    /// <c>ServiceTypeDefaults.Override(new GraphPipelineType(), FailureReportDrainSeconds, n)</c> before Register.
    /// </summary>
    public const string FailureReportDrainSeconds = "FailureReportDrainSeconds";

    /// <summary>The container of every graph pipeline type's implementation rows, <c>pipe.GraphPipelineConfiguration</c>.</summary>
    public const string ContainerName = "GraphPipelineConfiguration";

    private IReadOnlyDictionary<string, object>? _declaredDefaults;

    /// <summary>Initializes a new instance of the <see cref="GraphPipelineTypeBase{TIn, TOut}"/> class.</summary>
    /// <param name="name">The implementation's name, as a pipeline's domain row gives it.</param>
    /// <param name="displayName">The display name of this pipeline type.</param>
    /// <param name="description">What a pipeline of this type is.</param>
    /// <param name="runModeName">The run mode a run of this type is carried out in.</param>
    protected GraphPipelineTypeBase(string name, string displayName, string description, string runModeName)
        : base(name, name, displayName, description, runModeName, category: "ETL", defaultContainerName: ContainerName)
    {
        // Every run is judged against evaluations, so a host that runs pipelines without the evaluations of components and of pipeline runs is miswired (FDW-3865, FDW-9496); the status of a data set is judged by the pipelines that write it
        // and their latest runs, which this option registers a reader of (FDW-4488). A host that never attached this option is asked for neither.
        Requires<IEvaluations<ComponentRun>>(RunEvaluationLog<ServiceRequirement>.EvaluatorNotRegistered);
        Requires<IEvaluations<PipelineRun>>(RunEvaluationLog<ServiceRequirement>.PipelineRunEvaluationsNotRegistered);

        // The runs that wait are judged by the Waits evaluations through the evaluations of the run queue (FDW-9495): the hold gate at admission and the reporter of the monitor.
        Requires<IEvaluations<RunQueue>>(WaitEvaluationLog<ServiceRequirement>.RunQueueEvaluationsNotRegistered);
        Requires<IDataSetWriterRuns>(GraphLog<ServiceRequirement>.DataSetWriterRunsNotRegistered);
    }

    // What a pipeline holds and starts, and its fingerprint (FDW-11040): a save and a run compare it.
    private static void RegisterContent(IServiceCollection services)
    {
        services.TryAddSingleton<IPipelineContentForm>(sp => new PipelineContentForm(sp.GetService<ILogger<PipelineContentForm>>()));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IRunContentSaveGate>(sp => new RunContentSaveGate(
            sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<IAuthenticationContextAccessor>(), sp.GetRequiredService<TimeProvider>(),
            sp.GetService<ILogger<RunContentSaveGate>>()));
        services.TryAddScoped<IRunRightsRemoval>(sp => new RunRightsRemoval(
            sp, sp.GetRequiredService<IPipelineChangeRight>(), sp.GetRequiredService<IAuthenticationContextAccessor>(),
            sp.GetService<ILogger<RunRightsRemoval>>()));
        services.TryAddScoped<IPipelineClosures>(sp => new PipelineClosures(
            sp.GetRequiredService<IPipelineConfigurationProvider>(),
            sp.GetRequiredService<ITransformationConfigurationProvider>(),
            sp.GetRequiredService<IPipelineContentForm>(),
            sp.GetRequiredService<IDataSetConfigurationProvider>(),
            sp.GetService<ILogger<PipelineClosures>>()));
    }

    /// <summary>
    /// The Initialize body every graph pipeline type sets in its own constructor, as <c>Initialization((host, loggerFactory) => GraphInitialization(this, host, loggerFactory))</c>: the graph configuration provider registered on the Pipeline
    /// domain provider under the option's name, the component types checked against their builders and declared settings, and the build contributions
    /// constructed and checked against every builder's needs.
    /// </summary>
    /// <param name="type">The graph pipeline type being initialized: its name keys the row provider.</param>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">The logger factory, if the host has one.</param>
    /// <returns>The host, or every gap found.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected static Result<IHost> GraphInitialization(GraphPipelineTypeBase<TIn, TOut> type, IHost host, ILoggerFactory? loggerFactory)
    {
        var services = host.Services;

        // One domain, one implementation: the engine's provider registers under its own
        // name on the Pipeline domain provider. There is no intermediate row to
        // mint or resolve -- pipe.Pipeline already names the implementation.
        services.GetRequiredService<IPipelineConfigurationProvider>()
            .Register(type.Name, services.GetRequiredService<GraphPipelineConfigurationProvider>());

        // Why here, when the host starts (FDW-6133): a component type from another package that ships no builder, or declares a setting with no data type,
        // would otherwise be found when a graph using it is built.
        var logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger(type.GetType()).ForOwner<GraphPipelineTypeBase<TIn, TOut>>();
        List<IGenericMessage> gaps =
        [
            .. GraphFlowBuilder.TypeBuilderMismatches(ComponentTypes.All(), FlowStepBuilders.All(), FlowComponentBuilders.All(), logger),
            .. ComponentSettings.DataTypesNotDeclared(ComponentTypes.All(), logger),
        ];

        // Why the contributions are constructed here (FDW-6132, FDW-6240): a contribution registered twice, or one whose own dependency is missing, would
        // otherwise be found when a graph using its component type is built; each is refused by its own code, and one no builder needs is a warning only.
        // They are scoped, so they are constructed in a scope of their own.
        using var scope = services.CreateScope();
        gaps.AddRange(PipelineRunPerson.JudgeServiceGaps(services, logger));
        gaps.AddRange(PipelineConfigurationRequirements.Gaps(type, logger));

        // Why here (FDW-8269): the start of every run judges the data sets the pipeline reaches under the read's nesting rule, so a host that runs pipelines
        // without the check could start no run; it is refused as it starts, not at its first trigger. Asked only of a host that runs pipelines (one whose
        // PipelineRuns row names its operational store), as the run services are (PipelineRunPerson.JudgeServiceGaps): a host that only reads graph pipelines starts none.
        if (services.GetService<IHostPipelineRuns>() is { HostsAtOnceRuns: true } && services.GetService<IDataSetNestingCheck>() is null)
        {
            gaps.Add(GraphLog<GraphPipelineTypeBase<TIn, TOut>>.DataSetNestingCheckMissing(logger, type.Name));
        }
        var contributions = FlowBuildNeeds.Resolve(scope.ServiceProvider, logger);
        if (contributions.IsCancelled)
        {
            return contributions.PassUp<IHost>();
        }

        if (!contributions.HasSucceeded(out var contributionsValue) || contributionsValue is null)
        {
            return Failure.From([.. gaps, .. contributions.PassUp().Messages]);
        }

        _ = FlowBuildNeeds.Unused(contributionsValue, FlowStepBuilders.All(), FlowComponentBuilders.All(), logger);
        gaps.AddRange(FlowBuildNeeds.Gaps(FlowStepBuilders.All(), FlowComponentBuilders.All(), contributionsValue, logger));

        // Not here, the work that needs the operational store (FDW-8827, FDW-9078): this phase is synchronous, and that work reads the store, so it is done by the hosted services' own StartAsync, which the
        // host awaits before it listens (PipelineExecutionBackgroundService, PipelineAtOnceRecoveryService).
        return gaps.Count == 0 ? Result<IHost>.Succeeded(host) : Failure.From(gaps);
    }

    /// <summary>
    /// The Register body every graph pipeline type sets in its own constructor, as <c>Registration((builder, loggerFactory) => GraphRegistration(this, builder, loggerFactory))</c>: the declared defaults read, the build contributions registered,
    /// the graph factory and providers, the readers of a data set's writers, the graph configuration provider, the run services
    /// (<see cref="PipelineExecutionRegistration"/>) and the graph pipeline provider registered into the domain's provider of ETL pipelines.
    /// </summary>
    /// <param name="type">The graph pipeline type being registered: its name, declared defaults, path and container.</param>
    /// <param name="builder">The host builder.</param>
    /// <param name="loggerFactory">The logger factory, if the host has one.</param>
    /// <returns>The builder, or the failure that stops registration.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected static Result<IHostApplicationBuilder> GraphRegistration(GraphPipelineTypeBase<TIn, TOut> type, IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        var declared = DeclaredRunValues(type, loggerFactory);
        if (!declared.HasSucceeded(out var declaredValue) || declaredValue is not { } values)
            return declared.PassUp<IHostApplicationBuilder>();

        // Why the graph pipeline type registers the contributions (FDW-6240): a component type's builder is a TypeOption joined by its module initializer, so
        // its package has no Register phase of its own; it names its contributions in Needs, and every one is registered here, once.
        var contributions = FlowBuildNeeds.Register(
            builder.Services, FlowStepBuilders.All(), FlowComponentBuilders.All(), (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger(type.GetType()).ForOwner<GraphPipelineTypeBase<TIn, TOut>>());
        if (!contributions.IsSuccess)
        {
            return contributions.PassUp<IHostApplicationBuilder>();
        }

        // Factory - DI handles all constructor dependencies
        builder.Services.TryAdd(new ServiceDescriptor(
            typeof(IGraphPipelineFactory),
            sp => new GraphPipelineFactory(
                sp.GetRequiredService<ILogger<GraphPipelineFactory>>(),
                sp.GetRequiredService<ILoggerFactory>(),
                sp.GetRequiredService<IFlowExecutor>(),
                sp.GetRequiredService<Fdw.Data.Abstractions.IInMemoryJoinPolicy>(),
                sp.GetService<IDataGatewayProvider>(),
                sp.GetService<IConnectionProvider>(),
                sp.GetService<IDataStoreProvider>(),
                sp.GetService<IDataSetConfigurationProvider>(),
                sp.GetService<IConnectionConfigurationProvider>(),
                () => sp.GetRequiredService<IPipelineRunStarter>(),
                sp.GetService<IEtlGateway>(),
                sp.GetService<IRuleNotifier>(),
                sp.GetService<ITransformationConfigurationProvider>(),
                sp.GetService<IEffectiveSettingsProvider>(),
                sp.GetService<IExecutionTracker>(),
                sp.GetService<RunningFlows>(),
                sp.GetService<IEvaluations<ComponentRun>>(),
                sp.GetService<TimeProvider>(),
                sp.GetServices<IFlowBuildContribution>(),
                sp.GetService<IPipelineRunOutputs>(),
                sp.GetService<IPipelineStepClaims>(),
                sp.GetService<IRunStream>(),
                new FlowAskServices(() => sp.GetRequiredService<IAnswerRequests>(), () => sp.GetRequiredService<IAnswerPolicies>(), () => sp.GetRequiredService<IPipelineConfigurationProvider>()))
            {
                EvaluationDrainSeconds = values.EvaluationDrainSeconds,
                ReportQueueCapacity = values.ReportQueueCapacity,
                ReportDrainSeconds = values.ReportDrainSeconds,
                CommittedReportSeconds = values.CommittedReportSeconds,
                UnmatchedKeySample = values.UnmatchedKeySample,
            },
            ServiceLifetime.Scoped));
        builder.Services.TryAdd(new ServiceDescriptor(
            typeof(IGraphPipelineProvider),
            sp => new GraphPipelineProvider(sp.GetRequiredService<IGraphPipelineFactory>(), sp.GetService<ILogger<GraphPipelineProvider>>()),
            ServiceLifetime.Scoped));

        // Which pipelines write each data set, read from the pipelines themselves, and the latest run of each, for the status of a data set (FDW-4488).
        builder.Services.TryAddScoped<IDataSetWriters, DataSetWriters>();
        builder.Services.TryAddScoped<IDataSetWriterRuns, DataSetWriterRuns>();
        RegisterContent(builder.Services);

        builder.Services.TryAddSingleton(sp => new GraphPipelineConfigurationProvider(
            sp.GetRequiredService<ILogger<GraphPipelineConfigurationProvider>>(),
            sp.GetRequiredService<IConfigurationGatewayProvider>(),
            PipelineTypes.ConfigurationConnection, type.PathName, type.Container));

        // What a pipeline no longer holds is released in the write that removed it: a component's evaluations (FDW-8120).
        builder.Services.TryAddSingleton<IEvaluationSubjectRelease>(sp => new EvaluationSubjectRelease(
            OperationsServiceTypes.ConfigurationConnection, sp.GetService<ILogger<EvaluationSubjectRelease>>()));
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IPipelineChildRemovalRelease, ComponentEvaluationRelease>());
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IEvaluationSubjectChangeRight, PipelineEvaluationChangeRight>());

        var recorded = RegisterRunWork(type, builder.Services, loggerFactory);
        if (!recorded.IsSuccess)
            return recorded.PassUp<IHostApplicationBuilder>();
        type.RegisterInPipelineProvider(builder.Services);

        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A destination writes what it has committed at most every 10 seconds, besides its first commit, a target emptied and its final figure (FDW-4957); a report
    /// of unmatched keys carries at most 10 of them (FDW-4988); the end of a run waits at most 30 seconds for its component figures to be judged against
    /// evaluations (FDW-7424); at most 1000 step records of a run wait to be written, and the end of a run waits at most 30 seconds for them (FDW-9639); at most 16 records of a
    /// run (its move to Running, failure kind and end) wait to be written and its end waits at most 30 seconds for them, and at most 4 failure reports wait to be
    /// judged and the end of a run waits at most 60 seconds for its report (FDW-9639); an ETL host reads the run limits again every 15 seconds (FDW-9639).
    /// </remarks>
    public override IReadOnlyDictionary<string, object> DeclaredDefaults
        => _declaredDefaults ??= ServiceTypeDefaults.With(base.DeclaredDefaults, (CommittedReportSeconds, 10), (UnmatchedKeySample, 10), (EvaluationDrainSeconds, 30), (ReportQueueCapacity, 1000), (ReportDrainSeconds, 30),
            (RunRecordQueueCapacity, 16), (RunRecordDrainSeconds, 30), (FailureReportQueueCapacity, 4), (FailureReportDrainSeconds, 60), (RunLimitRefreshSeconds, 15));

    // The run queue and the services that run, hold and record runs, as the host's PipelineRuns row decides them, the execution-inspection services, the writers
    // of a run's records and the refresh of the run limits (FDW-9639), or the coded failure that stops registration.
    [ReturnsResultCodes(60369, 61170, 90002, 91010)]
    [ReturnsResultCodeRange(69639, 69640)]
    private static Result RegisterRunWork(GraphPipelineTypeBase<TIn, TOut> type, IServiceCollection services, ILoggerFactory? loggerFactory)
    {
        var queue = PipelineExecutionRegistration.RegisterPipelineExecutionQueue(services, loggerFactory);
        if (!queue.IsSuccess)
            return queue;
        PipelineExecutionRegistration.RegisterAdditionalServices(services);
        var recorded = RegisterRunRecords(type, services, loggerFactory);
        return !recorded.IsSuccess ? recorded : RegisterRunLimitRefresh(type, services, loggerFactory);
    }

    // The refresh of the run limits (FDW-9639), on a host that runs pipelines: one whose PipelineRuns row names its operational store, as the run queue's hosted services do.
    [ReturnsResultCodes(60369)]
    private static Result RegisterRunLimitRefresh(GraphPipelineTypeBase<TIn, TOut> type, IServiceCollection services, ILoggerFactory? loggerFactory)
    {
        if (!TryDeclared(type, RunLimitRefreshSeconds, 1, out var refreshSeconds))
            return Failure.From(GraphLog<GraphPipelineTypeBase<TIn, TOut>>.RunLimitRefreshSecondsNotDeclared(
                (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger(type.GetType()).ForOwner<GraphPipelineTypeBase<TIn, TOut>>(), type.Name, RunLimitRefreshSeconds));
        if (RegisteredHostPipelineRuns.Of(services) is { HostsAtOnceRuns: true })
        {
            services.AddHostedService(sp => new PipelineRunLimitRefresh(
                sp.GetRequiredService<PipelineRunScheduler>(), sp.GetRequiredService<IServiceScopeFactory>(), TimeSpan.FromSeconds(refreshSeconds), sp.GetRequiredService<TimeProvider>(),
                sp.GetService<ILogger<PipelineRunLimitRefresh>>()));
        }

        return Result.Succeeded();
    }

    // The writers of a run's records and of its failure report (FDW-9639), with the options the type declares. Why Wait for both: a run's records and its failure
    // report are the run's account of itself; a lost one is a wrong account, so a run that finds a queue full waits for room. A run makes a handful of each.
    [ReturnsResultCodes(90002, 91010)]
    [ReturnsResultCodeRange(69639, 69640)]
    private static Result RegisterRunRecords(GraphPipelineTypeBase<TIn, TOut> type, IServiceCollection services, ILoggerFactory? loggerFactory)
    {
        var logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger(type.GetType()).ForOwner<GraphPipelineTypeBase<TIn, TOut>>();
        var records = BufferedWriterDefaults.Resolve(type, "IPipelineRunRecords", FullQueueRules.Wait, RunRecordQueueCapacity, RunRecordDrainSeconds, logger);
        if (!records.HasSucceeded(out var recordsValue) || recordsValue is not { } recordOptions)
            return records.PassUp();
        var reports = BufferedWriterDefaults.Resolve(type, "IPipelineFailureReports", FullQueueRules.Wait, FailureReportQueueCapacity, FailureReportDrainSeconds, logger);
        if (!reports.HasSucceeded(out var reportsValue) || reportsValue is not { } reportOptions)
            return reports.PassUp();
        PipelineExecutionRegistration.RegisterRunRecords(services, recordOptions, reportOptions);
        return Result.Succeeded();
    }

    // The values the type declares for its runs, or the coded failure that stops registration: one not declared, or out of its range.
    [ReturnsResultCodes(60351, 60353)]
    [ReturnsResultCodeRange(60366, 60368)]
    private static Result<RunValues> DeclaredRunValues(GraphPipelineTypeBase<TIn, TOut> type, ILoggerFactory? loggerFactory)
    {
        var logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger(type.GetType()).ForOwner<GraphPipelineTypeBase<TIn, TOut>>();
        if (!TryDeclared(type, CommittedReportSeconds, 0, out var committedReportSeconds))
            return Failure.From(GraphLog<GraphPipelineTypeBase<TIn, TOut>>.CommittedReportSecondsNotDeclared(logger, type.Name, CommittedReportSeconds));
        if (!TryDeclared(type, UnmatchedKeySample, 0, out var unmatchedKeySample))
            return Failure.From(GraphLog<GraphPipelineTypeBase<TIn, TOut>>.UnmatchedKeySampleNotDeclared(logger, type.Name, UnmatchedKeySample));
        if (!TryDeclared(type, EvaluationDrainSeconds, 1, out var evaluationDrainSeconds))
            return Failure.From(GraphLog<GraphPipelineTypeBase<TIn, TOut>>.EvaluationDrainSecondsNotDeclared(logger, type.Name, EvaluationDrainSeconds));
        if (!TryDeclared(type, ReportQueueCapacity, 1, out var reportQueueCapacity))
            return Failure.From(GraphLog<GraphPipelineTypeBase<TIn, TOut>>.ReportQueueCapacityNotDeclared(logger, type.Name, ReportQueueCapacity));
        if (!TryDeclared(type, ReportDrainSeconds, 1, out var reportDrainSeconds))
            return Failure.From(GraphLog<GraphPipelineTypeBase<TIn, TOut>>.ReportDrainSecondsNotDeclared(logger, type.Name, ReportDrainSeconds));
        return Result<RunValues>.Succeeded(new RunValues(committedReportSeconds, unmatchedKeySample, evaluationDrainSeconds, reportQueueCapacity, reportDrainSeconds));
    }

    // Whether the type declares a whole number of at least the least for the key, and the number.
    private static bool TryDeclared(GraphPipelineTypeBase<TIn, TOut> type, string key, int least, out int value)
    {
        if (ServiceTypeDefaults.TryResolve(type, key, out var declared) && declared is int number && number >= least)
        {
            value = number;
            return true;
        }

        value = 0;
        return false;
    }

    // The domain's provider of ETL pipelines: the first graph pipeline type to register adds it over the pipe.Pipeline configuration provider, and every
    // graph pipeline type then registers its own provider into it under its name, wrapping whatever registration is there.
    private void RegisterInPipelineProvider(IServiceCollection services)
    {
        var existing = services.FirstOrDefault(descriptor => descriptor.ServiceType == typeof(IEtlPipelineProvider));
        Func<IServiceProvider, IEtlPipelineProvider> inner = existing?.ImplementationFactory is { } registered
            ? sp => (IEtlPipelineProvider)registered(sp)
            : NewPipelineProvider;
        if (existing is not null)
        {
            services.Remove(existing);
        }

        services.AddScoped<IEtlPipelineProvider>(sp =>
        {
            var provider = inner(sp);
            var factoryResult = provider.Register(Name, () => sp.GetRequiredService<IGraphPipelineProvider>());
            if (!factoryResult.IsSuccess)
            {
                ServiceTypeLog<GraphPipelineTypeBase<TIn, TOut>>.OptionFactoryRegistrationFailed(
                    (sp.GetService<ILoggerFactory>()?.CreateLogger(GetType()) ?? NullLogger.Instance).ForOwner<GraphPipelineTypeBase<TIn, TOut>>(),
                    GetType().Name, Name, nameof(IGraphPipelineFactory), factoryResult.CurrentMessage);
                throw new UnsuccessfulResultException(factoryResult);
            }

            return provider;
        });
    }

    private static IEtlPipelineProvider NewPipelineProvider(IServiceProvider sp)
    {
        var provider = new EtlPipelineProvider(
            sp.GetService<ILoggerFactory>()?.CreateLogger<EtlPipelineProvider>() ?? NullLogger<EtlPipelineProvider>.Instance);
        var log = sp.GetService<ILoggerFactory>()?.CreateLogger<PipelineTypes>() ?? NullLogger<PipelineTypes>.Instance;
        ServiceTypeLog<PipelineTypes>.DomainProviderConstructing(log, nameof(PipelineTypes), provider.GetType().Name);
        if (sp.GetService<IPipelineConfigurationProvider>() is { } configurationProvider)
        {
            var attached = provider.Register(configurationProvider);
            if (!attached.IsSuccess)
            {
                ServiceTypeLog<PipelineTypes>.DomainConfigurationSourceRejected(log, nameof(PipelineTypes), provider.GetType().Name, configurationProvider.GetType().Name, attached.CurrentMessage);
                throw new UnsuccessfulResultException(attached);
            }

            ServiceTypeLog<PipelineTypes>.DomainConfigurationSourceAttached(log, nameof(PipelineTypes), provider.GetType().Name, configurationProvider.GetType().Name);
        }
        else
        {
            ServiceTypeLog<PipelineTypes>.DomainHasNoConfigurationSource(
                log, nameof(PipelineTypes), provider.GetType().Name, typeof(IImplementationConfigurationProvider<IPipelineImplementationConfiguration>).ToString());
        }

        return provider;
    }

    // What the type declares for its runs, resolved at registration and handed to the factory.
    private sealed record RunValues(int CommittedReportSeconds, int UnmatchedKeySample, int EvaluationDrainSeconds, int ReportQueueCapacity, int ReportDrainSeconds);
}
