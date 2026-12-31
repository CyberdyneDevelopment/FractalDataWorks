using Fdw.Services.Etl.Content;
using Fdw.Services.Pipelines.Abstractions.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Buffering;
using Fdw.Services.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs.Building;
using Fdw.Services.Etl.Graphs.Logging;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.EtlGateway;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Settings;
using Fdw.Data.Transformations.Configuration;
using Fdw.Services.Etl.Transforms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// A graph pipeline (FDW-1396): the stored components and links, turned into a flow graph and run by the row-flow engine.
/// </summary>
/// <remarks>
/// <para>
/// A run reads each source through the data gateway, moves rows between components in batches along the links, and loads each
/// destination through the same load mechanism a pipeline's own load uses. A run takes the parameters the graph declares (FDW-1549):
/// the values are checked against the declared names, types and required flags, then declared in the root scope beside the
/// variables. It does not yet run in test mode, fire notification or start-pipeline hooks, or move a watermark: a run that is
/// asked for any of them is refused, not run without them.
/// </para>
/// </remarks>
public sealed class GraphPipeline : EtlPipelineBase
{
    private readonly GraphPipelineConfiguration _configuration;
    private readonly ILogger<GraphPipeline> _logger;
    private readonly IFlowExecutor _flowExecutor;
    private readonly IDataGatewayProvider? _dataGateways;
    private readonly IConnectionProvider? _connectionProvider;
    private readonly IDataStoreProvider? _dataStoreProvider;
    private readonly IDataSetConfigurationProvider? _dataSets;
    private readonly IConnectionTypeResolver? _connectionTypes;
    private readonly Func<IPipelineRunStarter>? _runStarter;
    private readonly IEtlGateway? _etlGateway;
    private readonly IRuleNotifier? _notifier;
    private readonly ITransformationConfigurationProvider? _transformations;
    private readonly IEffectiveSettingsProvider? _settings;
    private readonly Fdw.Data.Abstractions.IInMemoryJoinPolicy? _joinPolicy;
    private readonly IExecutionTracker? _tracker;
    private readonly RunningFlows? _runningFlows;
    private readonly IEvaluations<ComponentRun>? _evaluations;
    private readonly TimeProvider? _clock;
    private readonly FlowBuildContributions? _contributions;
    private readonly IPipelineRunOutputs? _runOutputs;
    private readonly IPipelineStepClaims? _stepClaims;
    private readonly IRunStream? _runStream;
    private readonly FlowAskServices? _askServices;
    private int _isExecuting;

    /// <summary>Initializes a new instance of the <see cref="GraphPipeline"/> class.</summary>
    /// <param name="configuration">The stored graph.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="flowExecutor">Runs the flow graph.</param>
    /// <param name="dataGateways">The data gateway provider a source reads through.</param>
    /// <param name="connectionProvider">The connection provider a destination's load checks capabilities with.</param>
    /// <param name="dataStoreProvider">The data store provider that resolves a container destination.</param>
    /// <param name="dataSets">The data set configuration provider that resolves a data set destination.</param>
    /// <param name="connectionTypes">Finds a connection's type, so a load is checked against the capabilities the type lists.</param>
    /// <param name="runStarter">Resolves the run starter an Execute Pipeline step starts its pipeline through, only when a step needs one (optional; required to run a graph that has an Execute Pipeline step).</param>
    /// <param name="etlGateway">The ETL gateway a SQL source or Execute SQL step runs its script through (optional; a graph with either refuses to build without it).</param>
    /// <param name="notifier">What sends a notification through a rule (optional; a graph with a Notify step refuses to run without it).</param>
    /// <param name="transformations">Reads the Built transformations a Compute tool applies (optional; a graph with a Compute tool refuses to run without it).</param>
    /// <param name="settings">The effective settings the transformations are compiled under (optional, as above).</param>
    /// <param name="tracker">Records how the steps of a tracked run went as child executions of the run (optional: an untracked host passes none and nothing is recorded).</param>
    /// <param name="runningFlows">What the live view reads: the run is listed there, component by component, while it runs (optional: a host without the view passes none).</param>
    /// <param name="evaluations">Judges what each component took in, passed on, rejected and how long it ran against the evaluations attached to it (FDW-9496) (a run refuses without it, and a host that runs pipelines refuses to start without it).</param>
    /// <param name="clock">The run's clock, which its Compute stages' calculations read the time from (optional; a Compute calculation that reads the time fails with ClockMissing without it).</param>
    /// <param name="contributions">The build contributions the host registered, which a component type from another package reads its services from (FDW-6132; optional: absent is a host that registered none).</param>
    /// <param name="runStream">Keeps the pieces the run gives the person it acts as (FDW-6140; optional: a host that keeps none writes none).</param>
    /// <param name="stepClaims">Claims a step that acts outside the run before it acts (FDW-6139; optional: a graph that has such a step refuses to build without it).</param>
    /// <param name="askServices">What an Ask component keeps its request with and judges its call by (FDW-6142; optional: a graph that has such a step refuses to build without it).</param>
    /// <param name="joinPolicy">Says whether a merge join or lookup ignores case when it matches text (FDW-8053; optional: a graph that has such a step refuses to build without it).</param>
    /// <param name="runOutputs">Records the outputs the run gives back when it ends (FDW-6136; optional: a graph that declares outputs fails when its run ends without it, since the outputs could not be recorded).</param>
    public GraphPipeline(
        GraphPipelineConfiguration configuration,
        ILogger<GraphPipeline> logger,
        IFlowExecutor flowExecutor,
        IDataGatewayProvider? dataGateways = null,
        IConnectionProvider? connectionProvider = null,
        IDataStoreProvider? dataStoreProvider = null,
        IDataSetConfigurationProvider? dataSets = null,
        IConnectionTypeResolver? connectionTypes = null,
        Func<IPipelineRunStarter>? runStarter = null,
        IEtlGateway? etlGateway = null,
        IRuleNotifier? notifier = null,
        ITransformationConfigurationProvider? transformations = null,
        IEffectiveSettingsProvider? settings = null,
        IExecutionTracker? tracker = null,
        RunningFlows? runningFlows = null,
        IEvaluations<ComponentRun>? evaluations = null,
        TimeProvider? clock = null,
        FlowBuildContributions? contributions = null,
        IPipelineRunOutputs? runOutputs = null,
        IPipelineStepClaims? stepClaims = null,
        IRunStream? runStream = null,
        FlowAskServices? askServices = null,
        Fdw.Data.Abstractions.IInMemoryJoinPolicy? joinPolicy = null)
        : base(logger)
    {
        _joinPolicy = joinPolicy;
        _configuration = configuration;
        _logger = logger ?? NullLogger<GraphPipeline>.Instance;
        _flowExecutor = flowExecutor;
        _dataGateways = dataGateways;
        _connectionProvider = connectionProvider;
        _dataStoreProvider = dataStoreProvider;
        _dataSets = dataSets;
        _connectionTypes = connectionTypes;
        _runStarter = runStarter;
        _etlGateway = etlGateway;
        _notifier = notifier;
        _transformations = transformations;
        _settings = settings;
        _tracker = tracker;
        _runningFlows = runningFlows;
        _evaluations = evaluations;
        _clock = clock;
        _contributions = contributions;
        _runOutputs = runOutputs;
        _stepClaims = stepClaims;
        _runStream = runStream;
        _askServices = askServices;
    }

    /// <inheritdoc />
    public override string Id => _configuration.Id.ToString();

    /// <inheritdoc />
    public override string Name => _configuration.Name;

    /// <inheritdoc />
    public override string PipelineType => "Graph";

    /// <inheritdoc />
    public override bool IsExecuting => _isExecuting == 1;

    /// <inheritdoc />
    [ReturnsResultCodes(20901)]
    public override Result Validate() => GraphShapeValidator.Validate(_configuration, _logger);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<IEtlPipelineExecutionResult>> Execute(CancellationToken cancellationToken = default)
        => Execute(PipelineExecutionOptions.Production, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<IEtlPipelineExecutionResult>> Execute(
        PipelineExecutionOptions options,
        CancellationToken cancellationToken = default)
        => RunToEnd(options, null, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Evaluated<IEtlPipelineExecutionResult>> Evaluate(
        PipelineExecutionOptions options,
        CancellationToken cancellationToken = default)
    {
        // Why the findings are collected and not judged again: a run already judges its components' figures as they finish, so a second judging would
        // fire every result policy twice.
        var findings = new RunEvaluationFindings();
        var ran = await RunToEnd(options, findings, cancellationToken).ConfigureAwait(false);
        // Why the failure carries the findings (FDW-7477): a rule on a result code fires mostly on a run that fails, and the caller
        // of an Evaluate sees which fired. The failure itself is the run's, unchanged.
        return Evaluated<IEtlPipelineExecutionResult>.Of(ran, findings.Snapshot());
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IEtlPipelineExecutionResult>> RunToEnd(
        PipelineExecutionOptions options,
        RunEvaluationFindings? findings,
        CancellationToken cancellationToken)
    {
        // A run is the execution the executor tracks: its id is what a notification, a started pipeline, a loaded row and a load's key stage carry, so a
        // run without one is refused rather than given an id no execution record names (FDW-4956).
        if (options.ExecutionId is not { } executionId)
        {
            return Failure.From(GraphLog<GraphPipeline>.RunHasNoExecutionId(_logger, Name));
        }

        if (Interlocked.CompareExchange(ref _isExecuting, 1, 0) != 0)
        {
            return Failure.From(EtlLog<GraphPipeline>.ExecutionFailed(_logger, Name, Guid.Empty, "Pipeline is already executing"));
        }

        var result = new EtlPipelineExecutionResult(executionId);
        try
        {
            EtlLog<GraphPipeline>.ExecutionStarted(_logger, Name, executionId);
            var ran = await Run(options, result, findings, cancellationToken).ConfigureAwait(false);
            result.Complete();
            return ran.IsSuccess
                ? Result<IEtlPipelineExecutionResult>.Succeeded(result)
                : ran.PassUp<IEtlPipelineExecutionResult>();
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            result.AddError($"Pipeline execution was cancelled: {ex.Message}");
            result.Complete();
            return Failure.From(EtlLog<GraphPipeline>.ExecutionFailed(_logger, Name, executionId, "Execution cancelled"));
        }
        catch (Exception ex)
        {
            result.AddError(ex.Message);
            result.Complete();
            return Failure.From(EtlLog<GraphPipeline>.ExecutionFailed(_logger, Name, executionId, ex.Message));
        }
        finally
        {
            Interlocked.Exchange(ref _isExecuting, 0);
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Run(
        PipelineExecutionOptions options, EtlPipelineExecutionResult result, RunEvaluationFindings? findings, CancellationToken cancellationToken)
    {
        var supplied = PipelineRunParameterValues.Verify(_configuration.Parameters, options.Parameters, _logger);
        if (!supplied.IsSuccess)
        {
            return supplied;
        }

        var valid = Validate();
        if (!valid.IsSuccess)
        {
            return valid;
        }

        if (_dataGateways is null)
        {
            return Failure.From(GraphLog<GraphPipeline>.RunDependencyMissing(_logger, Name, "the data gateway"));
        }

        // Why a run without the evaluator or without a tenant is refused and not run unjudged (FDW-3865, ruled by the evaluation base's owner): a host that runs
        // pipelines without the evaluator is miswired, and a figure and an alert belong to a tenant, so a run that has none cannot be judged.
        if (_evaluations is not { } evaluator)
        {
            return Failure.From(GraphLog<GraphPipeline>.RunDependencyMissing(_logger, Name, "the evaluations of components"));
        }

        // The clock stamps the moment each figure of the run is judged at (FDW-9493); a host that judges runs without one is miswired the same way.
        if (_clock is not { } clock)
        {
            return Failure.From(GraphLog<GraphPipeline>.RunDependencyMissing(_logger, Name, "the clock"));
        }

        if (options.TenantId is not { } tenantId)
        {
            return Failure.From(Fdw.Services.Etl.Execution.PipelineRunRecoveryLog<GraphPipeline>.RunHasNoTenant(_logger, result.ExecutionId, Name));
        }

        var notifiable = await CheckNotifications(tenantId, cancellationToken).ConfigureAwait(false);
        if (!notifiable.IsSuccess)
        {
            return notifiable;
        }

        using var live = _runningFlows?.Begin(result.ExecutionId);

        // The tables the run looks up because they are not recorded are held for this run only and gone when its steps end, however they end (FDW-7988).
        using var held = RunContainers.Open(result.ExecutionId);
        return await RunSteps(options, result, _dataGateways, new EvaluationScope(evaluator, tenantId, findings, clock), RunOptions(options, live), cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RunSteps(
        PipelineExecutionOptions options, EtlPipelineExecutionResult result, IDataGatewayProvider dataGateways, EvaluationScope evaluations, FlowRunOptions flowOptions,
        CancellationToken cancellationToken)
    {
        var variables = GraphVariables.Declare(_configuration, options.Parameters, options.RunStarted, _logger);
        if (!variables.HasSucceeded(out var variablesValue) || variablesValue is null)
        {
            return variables.PassUp();
        }

        var resolved = await ResolveStages(options.Content, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue) || resolvedValue is null)
        {
            return resolved.PassUp();
        }

        var executor = new PipelineLoadExecutor(
            new LoadTargetResolver(_dataSets, _dataStoreProvider), _connectionProvider, _connectionTypes, _logger.ForOwner<PipelineLoadExecutor>());
        var scope = GraphScope.RenderValues(_configuration, ParameterValues(options), _logger);
        if (!scope.HasSucceeded(out var scopeValue) || scopeValue is null)
        {
            return scope.PassUp();
        }

        var runSettings = await RunSettingsOf(options, cancellationToken).ConfigureAwait(false);
        if (!runSettings.HasSucceeded(out var read) || read is null)
        {
            return runSettings.PassUp();
        }

        var joinTextRule = await JoinTextRule(cancellationToken).ConfigureAwait(false);
        var context = new FlowBuildContext(
            Name,
            _configuration.Id,
            result.ExecutionId,
            dataGateways.ByName(DataGatewayNames.Main),
            executor,
            _connectionProvider,
            DateTimeOffset.UtcNow,
            scopeValue,
            [],
            _logger.ForOwner<FlowBuildContext>(),
            read.CommitReportInterval,
            read.UnmatchedKeySample,
            joinTextRule,
            _contributions is null ? FlowBuildContributions.None : _contributions,
            _etlGateway,
            _notifier,
            resolvedValue.Built,
            resolvedValue.Chains,
            options.IsTestMode ? new GraphTestRun(options.MaxRowsPerSource, options.SkipDestinationWrites) : null,
            _clock)
        {
            StepClaims = _stepClaims,
            AskServices = _askServices,
            TenantId = evaluations.TenantId,
        };

        var pipeline = GraphFlowBuilder.Build(_configuration, context);
        if (!pipeline.HasSucceeded(out var pipelineValue) || pipelineValue is null)
        {
            return pipeline.PassUp();
        }

        var tally = new FlowRunTally(EvaluationReporting(evaluations, result.ExecutionId));

        // The step records are written in the background while the steps run (BufferedFlowReporter over ExecutionFlowReporter, FDW-9639). Why the run drains them
        // before it returns: the tracker lives in the run's scope, which ends with the run, and the run's end reads and closes its step records (the failure report,
        // a cancel, the open records). The drain is bounded by ReportDrainSeconds; past it the writer logs how many were not written and the run returns its own result.
        using var reporter = ReporterOf(options);
        var pieces = PiecesOf(options, read.StreamRetention);
        var steps = StepContextOf(options, result.ExecutionId, variablesValue, tally, flowOptions, reporter, read.StreamRetention);
        var ran = await RunToEnd(token => pipelineValue.Run(steps, token), pieces, reporter, cancellationToken).ConfigureAwait(false);
        if (!ran.IsSuccess)
        {
            return ran;
        }

        RecordCounts(result, tally, context);
        return await RecordOutputs(variablesValue, result.ExecutionId, evaluations.TenantId, options.PersonId, cancellationToken).ConfigureAwait(false);
    }

    // The steps, then their pieces, and whatever happens the end of both writers.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> RunToEnd(
        Func<CancellationToken, Task<Result>> run, RunPieceQueue? pieces, BufferedFlowReporter? reporter, CancellationToken cancellationToken)
    {
        try
        {
            var ran = await run(cancellationToken).ConfigureAwait(false);
            return ran.IsSuccess && pieces is not null ? await pieces.Settled(cancellationToken).ConfigureAwait(false) : ran;
        }
        finally
        {
            if (pieces is not null)
            {
                // However the run ended, a stopped host included: its pieces are written or given up before it is recorded as ended and its claim passes on.
                await pieces.DisposeAsync().ConfigureAwait(false);
            }

            if (reporter is not null)
            {
                // Why None: a cancelled run still writes its cancelled steps' records while the drain lasts; the declared limit is what ends it.
                _ = await reporter.Drain(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    // What the run gives back (FDW-6136): written once, after the steps succeeded and before the run is recorded as ended, so a pipeline that waits for it finds them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RecordOutputs(FlowVariables variables, Guid executionId, Guid tenantId, Guid? personId, CancellationToken cancellationToken)
    {
        if (_configuration.Outputs.Count == 0)
        {
            return Result.Succeeded();
        }

        var collected = GraphRunOutputs.Collect(_configuration, variables, _logger);
        if (!collected.HasSucceeded(out var collectedValue) || collectedValue is null)
        {
            return collected.PassUp();
        }

        return _runOutputs is null
            ? Failure.From(PipelineOutputLog<GraphPipeline>.NotWritten(_logger, executionId, "the host registers no store for the outputs of a run"))
            : await _runOutputs.Record(executionId, tenantId, personId, collectedValue, cancellationToken).ConfigureAwait(false);
    }

    // Why the executor is always wrapped: a component's figures are judged against the evaluations of the run's tenant (FDW-3865); a run without the evaluator
    // or a tenant was refused before it began.
    private RunEvaluationFlowExecutor EvaluationReporting(EvaluationScope evaluations, Guid executionId)
    {
        var componentIds = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in _configuration.Components)
        {
            componentIds.TryAdd(component.Name, component.Id);
        }

        return new RunEvaluationFlowExecutor(
            _flowExecutor, Name, evaluations.TenantId, executionId, componentIds, evaluations.Evaluator, TimeSpan.FromSeconds(EvaluationDrainSeconds), evaluations.Clock, _logger,
            evaluations.Findings);
    }

    // What a run is judged by: the evaluations of components, the tenant whose evaluations apply, and what an Evaluate collects the judgements in (none for an Execute).
    private readonly record struct EvaluationScope(IEvaluations<ComponentRun> Evaluator, Guid TenantId, RunEvaluationFindings? Findings, TimeProvider Clock);

    // Rows read are the rows that left a source; rows that reached a destination are the rows transformed on the way; rows
    // loaded are what the destinations' loads affected. Each is summed across every flow the run ran.
    private void RecordCounts(EtlPipelineExecutionResult result, FlowRunTally tally, FlowBuildContext context)
    {
        result.RecordsExtracted = Saturate(tally.Extracted);
        result.RecordsTransformed = Saturate(tally.Transformed);
        result.RecordsLoaded = Saturate(context.Destinations.Sum(destination => (long)destination.RowsLoaded));
        GraphLog<GraphPipeline>.RunFinished(
            _logger, Name, _configuration.Components.Count, result.RecordsExtracted, result.RecordsLoaded);
    }

    // The run's counts of rejected rows need no setting: they hold no row (FDW-1720), so there is no limit to state.
    private FlowRunOptions RunOptions(PipelineExecutionOptions options, RunLive? live)
        => new() { LinkCapacity = _configuration.LinkCapacity, PauseGate = options.PauseGate, Live = live };

    // Why before anything moves: a Built transformation or a chain of named transformations that no longer resolves must fail the run
    // naming it, not be found halfway through the data.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ResolvedStages>> ResolveStages(IReadOnlyList<RunContentEntry>? content, CancellationToken cancellationToken)
    {
        var components = _configuration.Components.ToList();
        var stages = components.SelectMany(component => component.Stages).ToList();
        // Why at this read (FDW-11040): the transformation compared is the one the run uses.
        var started = content is null ? null : new RunContentList(content, new PipelineContentForm());
        var built = await BuiltCalculationResolver.ResolveStarted(stages, _transformations, _settings, _logger, started, cancellationToken).ConfigureAwait(false);
        if (!built.HasSucceeded(out var builtValue) || builtValue is null)
        {
            return built.PassUp<ResolvedStages>();
        }

        var chains = await FieldTransformChains.ResolveStarted(components, _transformations, _logger, started, cancellationToken).ConfigureAwait(false);
        return !chains.HasSucceeded(out var chainsValue) || chainsValue is null
            ? chains.PassUp<ResolvedStages>()
            : Result<ResolvedStages>.Succeeded(new ResolvedStages(builtValue, chainsValue));
    }

    // Why before anything moves: a Notify component that cannot send (no notification service, or a rule that does not exist) is found
    // here, not after the data has been loaded.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CheckNotifications(Guid tenantId, CancellationToken cancellationToken)
    {
        foreach (var notify in _configuration.Components.Where(component => string.Equals(component.ComponentType, "Notify", StringComparison.OrdinalIgnoreCase)))
        {
            if (_notifier is null)
            {
                return Failure.From(NotifyLog<GraphPipeline>.NotifyRuleUnavailable(_logger, Name, notify.Name));
            }

            if (notify.NotificationRuleName is { } rule)
            {
                var exists = await _notifier.Exists(rule, tenantId, cancellationToken).ConfigureAwait(false);
                if (!exists.IsSuccess)
                {
                    return exists;
                }
            }
        }

        return Result.Succeeded();
    }

    // The values the run was started with, which the components are built with (FDW-1746): a source that names {{Name}} and a setting
    // bound to a parameter read them here. They are the ones the run has just verified against the declared parameters; a run started
    // with none has none, and nothing stands in for a missing one.
    internal static Dictionary<string, object?> ParameterValues(PipelineExecutionOptions options)
    {
        return options.Parameters is null
            ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(options.Parameters, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets how long, in seconds, the end of a run waits for its component figures to be judged against evaluations (FDW-7424): the limit the graph pipeline
    /// type declares, handed over by the factory. At least 1.
    /// </summary>
    public required int EvaluationDrainSeconds { get; init; }

    /// <summary>
    /// Gets how many step records of a run wait to be written before a step that reports one waits for room (FDW-9639): the capacity of the run's
    /// <see cref="BufferedFlowReporter"/>, which the graph pipeline type declares and the factory hands over. At least 1.
    /// </summary>
    public required int ReportQueueCapacity { get; init; }

    /// <summary>
    /// Gets how long, in seconds, the end of a run waits for its step records to be written (FDW-9639): the drain limit of the run's
    /// <see cref="BufferedFlowReporter"/>, which the graph pipeline type declares and the factory hands over. At least 1.
    /// </summary>
    public required int ReportDrainSeconds { get; init; }

    /// <summary>
    /// Gets how often, in seconds, a destination writes what it has committed when the settings state no interval (FDW-4957): the default the graph
    /// pipeline type declares, handed over by the factory. 0 writes after every commit.
    /// </summary>
    public required int CommittedReportSeconds { get; init; }

    /// <summary>
    /// Gets how many unmatched keys a report carries when the settings state no size (FDW-4988): the default the graph pipeline type declares, handed over by
    /// the factory. 0 carries only the count.
    /// </summary>
    public required int UnmatchedKeySample { get; init; }

    // The settings the run reads, once, when it starts (FDW-9639): its steps use these and read none. A run one of them refuses does not start.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<RunSettings>> RunSettingsOf(PipelineExecutionOptions options, CancellationToken cancellationToken)
    {
        var commitReportInterval = await CommitReportInterval(cancellationToken).ConfigureAwait(false);
        if (!commitReportInterval.HasSucceeded(out var commitReportIntervalValue))
            return commitReportInterval.PassUp<RunSettings>();
        var unmatchedKeySample = await UnmatchedKeySampleSize(cancellationToken).ConfigureAwait(false);
        if (!unmatchedKeySample.HasSucceeded(out var unmatchedKeySampleValue))
            return unmatchedKeySample.PassUp<RunSettings>();
        var streamRetention = await StreamRetentionOf(options, cancellationToken).ConfigureAwait(false);
        return !streamRetention.HasSucceeded(out var streamRetentionValue)
            ? streamRetention.PassUp<RunSettings>()
            : Result<RunSettings>.Succeeded(new RunSettings(commitReportIntervalValue, unmatchedKeySampleValue, streamRetentionValue));
    }

    // How many unmatched keys a report of this run carries (FDW-4988): the installation's setting when one is stated, else the type's declared default. Read once
    // per run; a stated value below zero refuses the run.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> UnmatchedKeySampleSize(CancellationToken cancellationToken)
    {
        if (_settings is null)
        {
            return Result<int>.Succeeded(UnmatchedKeySample);
        }

        var read = await _settings.Read<int>(SettingDefinitions.PipelineUnmatchedKeySample, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
        {
            return read.PassUp<int>();
        }

        if (found.TryGetValue(out var stated))
        {
            return stated < 0
                ? Failure.From(GraphLog<GraphPipeline>.UnmatchedKeySampleNegative(_logger, SettingDefinitions.PipelineUnmatchedKeySample, stated))
                : Result<int>.Succeeded(stated);
        }

        return Result<int>.Succeeded(UnmatchedKeySample);
    }

    // The interval a destination of this run writes what it has committed at (FDW-4957): the installation's setting when one is stated, else the
    // type's declared default. Read once per run; a stated value below zero refuses the run.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TimeSpan>> CommitReportInterval(CancellationToken cancellationToken)
    {
        if (_settings is null)
        {
            return Result<TimeSpan>.Succeeded(TimeSpan.FromSeconds(CommittedReportSeconds));
        }

        var read = await _settings.Read<int>(SettingDefinitions.PipelineCommittedReportSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
        {
            return read.PassUp<TimeSpan>();
        }

        if (found.TryGetValue(out var stated))
        {
            return stated < 0
                ? Failure.From(GraphLog<GraphPipeline>.CommittedReportSecondsNegative(_logger, SettingDefinitions.PipelineCommittedReportSeconds, stated))
                : Result<TimeSpan>.Succeeded(TimeSpan.FromSeconds(stated));
        }

        return Result<TimeSpan>.Succeeded(TimeSpan.FromSeconds(CommittedReportSeconds));
    }

    // A run that is tracked records how its steps went under its execution, through a writer of the run (BufferScopes.Run) that its end drains; an untracked
    // run records nothing. Why Wait: no step record is dropped or put out of order, so a step that reports into a full queue waits for room.
    private BufferedFlowReporter? ReporterOf(PipelineExecutionOptions options) =>
        _tracker is { } tracker && options.ExecutionId is { } runId
            ? new BufferedFlowReporter(
                new ExecutionFlowReporter(tracker, runId, options.TenantId, _logger),
                new BufferedWriterOptions(FullQueueRules.Wait, ReportQueueCapacity, TimeSpan.FromSeconds(ReportDrainSeconds)),
                _logger.ForOwner<BufferedFlowReporter>())
            : null;

    // A run is tracked when it states who it is for; only then may a step start another pipeline as a child of this run. An
    // untracked run has no identity, and a step that needs one refuses.
    private static FlowRunIdentity? IdentityOf(PipelineExecutionOptions options, Guid executionId, TimeSpan? streamRetention) =>
        options.ExecutionId is not null && options.TenantId is { } tenantId && options.RunRoles is { } roles
            ? new FlowRunIdentity(executionId, tenantId, roles) { PersonId = options.PersonId, ContinuesRun = options.ContinuesRun, Content = options.Content, StreamRetention = streamRetention }
            : null;

    // How long the run's stream keeps its pieces, read once when the run starts (FDW-9639) and carried on its identity; none for a run that keeps no stream (no
    // stream, no person) or that has no settings to read it from, whose stream then reads it itself. A run whose stream's retention is not set does not start.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TimeSpan?>> StreamRetentionOf(PipelineExecutionOptions options, CancellationToken cancellationToken)
    {
        if (_runStream is null || _settings is null || options.PersonId is null || options.TenantId is not { } tenantId)
            return Result<TimeSpan?>.NoValue();

        var read = await RunStreamRetention.Read(_settings, tenantId, _logger, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) ? read.PassUp<TimeSpan?>() : Result<TimeSpan?>.Succeeded(readValue);
    }

    // Whether this run's merge joins and lookups ignore case (FDW-8053), as the answer it is: only those steps refuse to build on a failed one.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> JoinTextRule(CancellationToken cancellationToken) =>
        _joinPolicy is null
            ? Failure.From(GraphLog<GraphPipeline>.JoinPolicyMissing(_logger, Name))
            : await _joinPolicy.IgnoresCase(cancellationToken).ConfigureAwait(false);

    // What the run's steps run with: its variables and tally, who it is for, and what pauses, limits and streams it.
    private FlowStepContext StepContextOf(
        PipelineExecutionOptions options, Guid executionId, FlowVariables variables, FlowRunTally tally, FlowRunOptions flowOptions, IFlowReporter? reporter, TimeSpan? streamRetention) =>
        new(variables, tally, flowOptions, _runStarter?.Invoke(), IdentityOf(options, executionId, streamRetention), reporter, null, options.PauseGate, options.StepLimit, _runStream);

    // The queue the run's pieces wait in, on a host that answers for one that cannot be written; it holds as many as the run's step records, and is waited for as long.
    private RunPieceQueue? PiecesOf(PipelineExecutionOptions options, TimeSpan? streamRetention) =>
        _runStream is QueuedRunStream stream && options.ExecutionId is { } executionId
            ? stream.Open(executionId, new RunPieceQueueSettings(ReportQueueCapacity, TimeSpan.FromSeconds(ReportDrainSeconds), streamRetention))
            : null;

    // What a run read of its settings when it started (FDW-9639).
    private sealed record RunSettings(TimeSpan CommitReportInterval, int UnmatchedKeySample, TimeSpan? StreamRetention);

    private static int Saturate(long value) => value > int.MaxValue ? int.MaxValue : (int)value;
}
