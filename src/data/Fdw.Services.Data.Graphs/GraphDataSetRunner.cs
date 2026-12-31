using System.Collections.Generic;
using System.Linq;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Graphs.Logging;
using Fdw.Services.Data.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs.Building;
using Fdw.Services.Etl.Graphs.Planning;
using Fdw.Services.Etl.Pipelines.Loads;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Graphs;

/// <summary>
/// Runs the graph of a Graph data set on the engine, in the host that serves the read, and collects the rows of its fields out (FDW-5291).
/// </summary>
/// <remarks>
/// <para>
/// No run record, tracking or live view: the run is a read, so only the graph and the engine's options are used. The graph's sources read through
/// the gateway the read arrived on, so each source, a nested data set included, is read for the caller with the caller's row rules.
/// </para>
/// <para>
/// A read ends in one of two ways: every row of the fields out, or a named failure. The row limit and the time limit stop the run at the first
/// breach and the rows read so far are dropped, so a part is never presented as the whole.
/// </para>
/// </remarks>
public sealed class GraphDataSetRunner : IGraphDataSetRunner
{
    private readonly GraphDataSetReadOptions _options;
    private readonly IServiceScopeFactory _scopes;
    private readonly FederationSettings? _federation;
    private readonly Fdw.Data.Abstractions.IInMemoryJoinPolicy? _joinPolicy;
    private readonly ILogger<GraphDataSetRunner> _logger;

    /// <summary>Initializes a new instance of the <see cref="GraphDataSetRunner"/> class.</summary>
    /// <param name="options">The row, time and link limits of a read.</param>
    /// <param name="scopes">Opens the scope each read takes its build contributions from (FDW-6240): contributions are scoped, and this runner is held by singletons.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="federation">
    /// The FDW-level federation settings (FDW-6806): the strategy a graph's reads across data stores run under (FDW-6970). Without them a graph that joins
    /// reads of more than one store is refused; every other graph reads as before.
    /// </param>
    /// <param name="joinPolicy">
    /// Says whether a join run in memory ignores case when it matches text (FDW-8053), asked on each read. Without it, or when it cannot answer, a graph
    /// with a merge join or a lookup that runs in memory is refused; every other graph reads as before, one whose joins are all pushed into a store included.
    /// </param>
    public GraphDataSetRunner(
        GraphDataSetReadOptions options, IServiceScopeFactory scopes, ILogger<GraphDataSetRunner>? logger = null, FederationSettings? federation = null,
        Fdw.Data.Abstractions.IInMemoryJoinPolicy? joinPolicy = null)
    {
        _options = options;
        _scopes = scopes;
        _federation = federation;
        _joinPolicy = joinPolicy;
        _logger = logger ?? NullLogger<GraphDataSetRunner>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IDictionary<string, object?>>>> Read(
        IDataGateway gateway, IGraphDataSetConfiguration dataSet, CancellationToken cancellationToken = default)
    {
        var limits = CheckLimits(dataSet.Name);
        if (!limits.IsSuccess)
        {
            return limits.PassUp<IReadOnlyList<IDictionary<string, object?>>>();
        }

        // Why both stated or neither (the store's own check): a graph with components and no stated end for its fields out has nowhere to read its rows from, so it is not bound.
        if (dataSet.FieldsOutComponent is not { Length: > 0 } component || dataSet.FieldsOutOutput is not { Length: > 0 } output || dataSet.Components.Count == 0)
        {
            return NotBound(dataSet.Name);
        }

        return await Run(gateway, dataSet, component, output, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<IDictionary<string, object?>>>> Run(
        IDataGateway gateway, IGraphDataSetConfiguration source, string component, string output, CancellationToken cancellationToken) =>
        RunGraph(gateway, source.Name, GraphDataSetPipelines.Read(source, _options.LinkCapacity), new GraphEnd(component, output), null, source.FederationStrategy, [.. source.FederationOptions], cancellationToken);

    // The run of a graph that is read and not loaded, under the limits of a read: a stored data set's, or a draft's with a test run that caps the rows each source gives (FDW-5454).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IReadOnlyList<IDictionary<string, object?>>>> RunGraph(
        IDataGateway gateway, string dataSet, GraphPipelineConfiguration graph, GraphEnd end, GraphTestRun? test, string? federationStrategy,
        IReadOnlyList<DataSetFederationOptionConfiguration> federationOptions, CancellationToken cancellationToken)
    {
        var collector = new GraphReadCollector(dataSet, _options.MaxRows, _logger);
        var variables = GraphVariables.Declare(graph, null, _logger);
        if (!variables.HasSucceeded(out var variablesValue) || variablesValue is null)
        {
            return RunFailed(dataSet, variables.PassUp());
        }

        // Why a test run is not planned (FDW-6969): it caps the rows each source gives, and a pushed query reads its sources as one. A cancel of the planning is passed up whole, never
        // as a failed run.
        var planned = test is null
            ? await GraphPushdownPlanner.Plan(graph, gateway, end, _logger, cancellationToken).ConfigureAwait(false)
            : Result<GraphPushdownPlan>.Succeeded(InMemoryForTest(graph.Name));
        if (!planned.HasSucceeded(out var plannedValue) || plannedValue is not { } plan)
        {
            return planned.PassUp<IReadOnlyList<IDictionary<string, object?>>>();
        }

        // Why a scope of the read's own (FDW-6240): build contributions are scoped, as a run's services are, and this runner is held by the singleton data gateway factories, so each read
        // takes its contributions from a scope that ends with it, resolved as the host's start resolves them; two reads never share an instance.
        using var scope = _scopes.CreateScope();
        var contributions = FlowBuildNeeds.Resolve(scope.ServiceProvider, _logger);
        if (!contributions.HasSucceeded(out var contributionsValue) || contributionsValue is null)
        {
            return RunFailed(dataSet, contributions.PassUp());
        }

        var context = BuildContext(graph, gateway, test, await JoinTextRule(dataSet, cancellationToken).ConfigureAwait(false), contributionsValue);
        var built = Build(graph, context, new GraphReadTerminal(end.Component, end.Output, collector.Write), plan, dataSet, federationStrategy, federationOptions);
        if (!built.HasSucceeded(out var builtValue) || builtValue is null)
        {
            return RunFailed(dataSet, built.PassUp());
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(_options.MaxRunSeconds));
        var step = new FlowStepContext(
            variablesValue, new FlowExecutor(), new FlowRunOptions { LinkCapacity = _options.LinkCapacity }, null, null);
        var ran = await RunFlow(builtValue, step, stop.Token).ConfigureAwait(false);
        return Outcome(dataSet, ran, collector, stop, cancellationToken);
    }

    // Why a cancel is answered here (FDW-9027): the flow throws OperationCanceledException when a cancel lands between its steps and answers a failure when it lands in a step, so one cancel gave two
    // answers by timing. FlowSequence throws on purpose for the ETL run, which records the cancel and reads the throw, so the graph read, the one caller that answers a result, converts at its boundary.
    // Both moments are the failure the engine gives: a cancel thrown between steps is answered with the engine's own cancel (FlowLog.RunCancelled, as FlowExecutor answers
    // a cancel that lands in a step), never with the exception's text. Outcome then judges by which token cancelled, a time limit or the caller, so a caller's cancel is
    // never the time limit.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RunFlow(FlowPipeline flow, FlowStepContext step, CancellationToken stopToken)
    {
        try
        {
            return await flow.Run(step, stopToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            return Cancelled.From(FlowLog<GraphDataSetRunner>.RunCancelled(_logger));
        }
    }

    // Whether this read's merge joins and lookups ignore case (FDW-8053), as the answer it is: only those steps refuse to build on a failed one.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> JoinTextRule(string dataSet, CancellationToken cancellationToken) =>
        _joinPolicy is null
            ? Failure.From(GraphRunnerLog<GraphDataSetRunner>.JoinPolicyMissing(_logger, dataSet))
            : await _joinPolicy.IgnoresCase(cancellationToken).ConfigureAwait(false);

    // A graph with no reads across data stores builds as before; one with them gets the gate its federation strategy lets them run through (FDW-6970).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<FlowPipeline> Build(
        GraphPipelineConfiguration graph, FlowBuildContext context, GraphReadTerminal terminal, GraphPushdownPlan plan, string dataSet, string? federationStrategy,
        IReadOnlyList<DataSetFederationOptionConfiguration> federationOptions)
    {
        if (plan.FederatedReads.Count == 0)
        {
            return GraphFlowBuilder.BuildRead(graph, context, terminal, plan);
        }

        var gate = Gate(graph.Name, plan, dataSet, federationStrategy, federationOptions);
        return !gate.HasSucceeded(out var gateValue) || gateValue is null ? gate.PassUp<FlowPipeline>() : GraphFlowBuilder.BuildRead(graph, context, terminal, plan, gateValue);
    }

    // The gate of the strategy the graph's federated reads run under, resolved where a Federated data set's is (FDW-6901): the data set's own strategy,
    // else the FDW-level default, and each option the data set's own value, else the FDW-level value, else the strategy's declared one. Reads in
    // parallel lets MaxParallelReads of them run at once, else one; OrdersSources starts the build side first, the order that lets a join's probe side
    // stream past what it holds. A strategy or option that cannot be resolved refuses the read.
    [ReturnsResultCodes(61014, 91010)]
    [ReturnsResultCodeRange(21207, 21208)]
    private Result<FlowReadGate> Gate(
        string graph, GraphPushdownPlan plan, string dataSet, string? federationStrategy, IReadOnlyList<DataSetFederationOptionConfiguration> federationOptions)
    {
        var resolved = FederationResolution.Resolve(_federation, dataSet, federationStrategy, federationOptions, _logger);
        if (!resolved.HasSucceeded(out var resolvedValue) || resolvedValue is not { } federation)
        {
            return resolved.PassUp<FlowReadGate>();
        }

        var settings = new FlowReadGateSettings(federation.ReadsInParallel ? federation.MaxParallelReads : 1, federation.OrdersSources);
        PushdownLog<GraphDataSetRunner>.FederatedReadsGated(
            _logger,
            graph,
            plan.FederatedReads.Count,
            federation.Strategy,
            $"strategy from {federation.StrategyFrom}; ReadsInParallel {federation.ReadsInParallel} from {federation.ReadsInParallelFrom}; "
            + $"MaxParallelReads {federation.MaxParallelReads} from {federation.MaxParallelReadsFrom}; OrdersSources {federation.OrdersSources} from {federation.OrdersSourcesFrom}; "
            + $"{settings.MaxConcurrentReads} at once, build side first {settings.BuildSideFirst}");
        return Result<FlowReadGate>.Succeeded(new FlowReadGate(settings, plan.FederatedReads.Count(read => read.BuildSide)));
    }

    private GraphPushdownPlan InMemoryForTest(string graph)
    {
        PushdownLog<GraphDataSetRunner>.TestRunInMemory(_logger, graph);
        return GraphPushdownPlan.None;
    }

    // Why no run record, tracking or live view: a read has nothing to record, so the context states only what the sources need, the gateway the read arrived on.
    private FlowBuildContext BuildContext(
        GraphPipelineConfiguration graph, IDataGateway gateway, GraphTestRun? test, Result<bool> joinIgnoresCase, FlowBuildContributions contributions) => new(
        graph.Name,
        graph.Id,
        Guid.NewGuid(),
        gateway,
        new PipelineLoadExecutor(new LoadTargetResolver(null, null), null, null, _logger.ForOwner<PipelineLoadExecutor>()),
        null,
        DateTimeOffset.UtcNow,
        new Dictionary<string, object?>(StringComparer.Ordinal),
        [],
        _logger.ForOwner<FlowBuildContext>(),
        TimeSpan.Zero,
        0,
        joinIgnoresCase,
        contributions,
        test: test);

    // Why the time limit is judged by who cancelled and not by the result: the run stops on a source linked to the caller's token, so a run the limit
    // stopped answers as cancelled, as one the caller stopped does, and only the tokens say whose stop it was. The limit's stop is this runner's own:
    // a failure (GraphDataSetTimeLimitExceeded). The caller's cancel passes up whole, never as a failed run (FDW-6067).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IReadOnlyList<IDictionary<string, object?>>> Outcome(
        string dataSet, Result ran, GraphReadCollector collector, CancellationTokenSource stop, CancellationToken cancellationToken)
    {
        if (!collector.Failure.IsSuccess)
        {
            return collector.Failure.PassUp<IReadOnlyList<IDictionary<string, object?>>>();
        }

        if (ran.IsSuccess)
        {
            return Result<IReadOnlyList<IDictionary<string, object?>>>.Succeeded(collector.Rows);
        }

        if (stop.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetTimeLimitExceeded"), _logger, Details(dataSet, "limit", $"{_options.MaxRunSeconds} seconds"));
        }

        return !ran.IsFailure
            ? ran.PassUp<IReadOnlyList<IDictionary<string, object?>>>()
            : RunFailed(dataSet, ran);
    }

    [ReturnsResultCodes(21032)]
    internal Result<IReadOnlyList<IDictionary<string, object?>>> NotBound(string dataSet) =>
        Failure.From(DataServiceResultCodes.ByName("GraphDataSetNotBound"), _logger, Details(dataSet));

    // Why a cancel passes up whole: a run step that was cancelled did not fail, and GraphDataSetRunFailed would answer the caller's cancel as a failed
    // run (FDW-6067; FDW-7870, r332: variables, contributions and built reached it with a cancel). Why the test is for a cancel exactly and not for
    // "not a failure": the three guards also hand it a success with no value, which is the run failure (FDW-7926).
    // Why the cause leads: the first coded failure message chooses the HTTP status and the category, so a source that refuses the caller answers 403 and one that cannot
    // be reached answers 502, as a read of the source itself does. The runner's own sentence comes last, so the reason a reader prints names the data set as before.
    [ReturnsResultCodes(21073, 91010)]
    [ReturnsCodesOfArgument(nameof(cause))]
    private Result<IReadOnlyList<IDictionary<string, object?>>> RunFailed(string dataSet, Result cause)
    {
        if (cause.IsCancelled)
        {
            return cause.PassUp<IReadOnlyList<IDictionary<string, object?>>>();
        }

        var details = Details(dataSet, "reason", cause.CurrentMessage ?? string.Empty);
        var own = Failure.From(DataServiceResultCodes.ByName("GraphDataSetRunFailed"), _logger, details);

        // A cause that succeeded and gave no value has nothing to carry.
        if (!cause.IsFailure)
        {
            return own;
        }

        var failure = cause.Caused(own.Messages[0]).WithDetails(details);

        // The cause's details win over the runner's: they are what its code and its message were written with.
        return (cause.Details is { } causeDetails ? failure.WithDetails(causeDetails) : failure).PassUp<IReadOnlyList<IDictionary<string, object?>>>();
    }

    [ReturnsResultCodes(21075)]
    internal Result CheckLimits(string dataSet)
    {
        if (_options.MaxRows < 1)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetLimitNotStated"), _logger, ResultDetails.Create("dataSet", dataSet, "limit", nameof(GraphDataSetReadOptions.MaxRows), "value", _options.MaxRows));
        }

        if (_options.MaxRunSeconds < 1)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetLimitNotStated"), _logger, ResultDetails.Create("dataSet", dataSet, "limit", nameof(GraphDataSetReadOptions.MaxRunSeconds), "value", _options.MaxRunSeconds));
        }

        return _options.LinkCapacity < 1
            ? Failure.From(DataServiceResultCodes.ByName("GraphDataSetLimitNotStated"), _logger, ResultDetails.Create("dataSet", dataSet, "limit", nameof(GraphDataSetReadOptions.LinkCapacity), "value", _options.LinkCapacity))
            : Result.Succeeded();
    }

    private static ResultDetails Details(string dataSet) => ResultDetails.Create("dataSet", dataSet);

    private static ResultDetails Details(string dataSet, string name, object value) => ResultDetails.Create("dataSet", dataSet, name, value);
}
