using Fdw.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Buffering;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Abstractions.Configuration;
using Fdw.Services.Etl.Projects.Abstractions.TypeCollections;
using Fdw.Services.Etl.Projects.Logging;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Resiliency;
using Fdw.Services.Resiliency.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Projects.Execution;

/// <summary>
/// Recursive orchestration engine for the OrchestrationNode hierarchy.
/// Branch nodes (CanHostPipelines=false) execute children sequentially in Ordinal order.
/// Leaf nodes (CanHostPipelines=true) execute pipeline memberships as their prerequisites allow, bounded by MaxParallelPipelines.
/// Stage-band nodes (NodeTypeId=StageNodeType.Id) additionally wrap their execution in IResiliencyExecutor.
/// </summary>
/// <remarks>
/// Flow:
/// 1. Resolve the root node via IOrchestrationNodeConfigurationProvider.Get(id) -- the provider composes the whole aggregate, so there is no depth to ask for.
/// 2. Transition root ExecutionItem → Running; broadcast.
/// 3. ExecuteNode(root): if CanHostPipelines → execute pipelines; else → foreach(child) ExecuteNode(child).
/// 4. Failure policy: ShouldHaltOnChildFailure reads StepFailurePolicy/StageFailurePolicy depending on level.
/// 5. Root completion: the root's end queued, the run's writer drained, then BroadcastNodeStatus. Node records go through IOrchestrationNodeRecords (FDW-9639).
/// </remarks>
public sealed class OrchestrationNodeOrchestrator : IOrchestrationNodeOrchestrator
{
    private static readonly int StageNodeTypeId = OrchestrationNodeTypes.ByName("Stage").Id;

    private readonly IOrchestrationNodeConfigurationProvider _nodeProvider;
    private readonly IEffectivePolicyResolver _policyResolver;
    private readonly IResiliencyExecutor _resiliencyExecutor;
    private readonly IExecutionTracker _tracker;
    private readonly IPipelineRunStarter _starter;
    private readonly IPipelineStatusBroadcaster _broadcaster;
    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly IOrchestrationNodeRecords _records;
    private readonly BufferedRunWriters _writers;
    private readonly ILogger<OrchestrationNodeOrchestrator> _logger;

    /// <summary>Initializes a new instance of <see cref="OrchestrationNodeOrchestrator"/>.</summary>
    /// <param name="nodeProvider">Reads the node and its children.</param>
    /// <param name="policyResolver">Resolves each node's policy.</param>
    /// <param name="resiliencyExecutor">Runs a Stage-band node under its resiliency policy.</param>
    /// <param name="tracker">Creates each child's execution item, which the pipelines it runs are started under.</param>
    /// <param name="starter">Starts the pipelines of a leaf node.</param>
    /// <param name="broadcaster">Tells anyone watching how the run goes.</param>
    /// <param name="pipelines">Reads the pipelines the run's organization is taken from.</param>
    /// <param name="records">The writer of the nodes' records, a writer of the run (FDW-9639).</param>
    /// <param name="writers">The writers of the run's scope, drained before the run tells anyone it ended.</param>
    /// <param name="logger">The logger.</param>
    public OrchestrationNodeOrchestrator(
        IOrchestrationNodeConfigurationProvider nodeProvider,
        IEffectivePolicyResolver policyResolver,
        IResiliencyExecutor resiliencyExecutor,
        IExecutionTracker tracker,
        IPipelineRunStarter starter,
        IPipelineStatusBroadcaster broadcaster,
        IPipelineConfigurationProvider pipelines,
        IOrchestrationNodeRecords records,
        BufferedRunWriters writers,
        ILogger<OrchestrationNodeOrchestrator>? logger = null)
    {
        _nodeProvider = nodeProvider;
        _policyResolver = policyResolver;
        _resiliencyExecutor = resiliencyExecutor;
        _tracker = tracker;
        _starter = starter;
        _broadcaster = broadcaster;
        _pipelines = pipelines;
        _records = records;
        _writers = writers;
        _logger = logger ?? NullLogger<OrchestrationNodeOrchestrator>.Instance;
    }

    /// <inheritdoc/>
    public async Task Execute(OrchestrationNodeExecutionRequest request, CancellationToken cancellationToken = default)
    {
        var configResult = await _nodeProvider.Get(request.RootNodeId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken)
            .ConfigureAwait(false);

        // A node that could not be read is said so with the read's own message; only a node that is not there is not found (FDW-8952).
        if (!configResult.HasSucceeded(out var config) || config is null)
        {
            await CompleteRootExecution(
                request,
                nodeName: request.RootNodeId.ToString("N"),
                configResult.IsFailure || configResult.IsCancelled
                    ? configResult.Caused(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.NodeNotRead(_logger, request.RootNodeId, string.Concat(configResult.CurrentMessage))).PassUp()
                    : Failure.From(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.NodeNotFound(_logger, request.RootNodeId)),
                orgId: null)
                .ConfigureAwait(false);
            return;
        }

        var rootNode = config;
        OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.NodeExecutionStarted(
            _logger, rootNode.Name, rootNode.NodeTypeId.ToString(System.Globalization.CultureInfo.InvariantCulture), request.ExecutionId, request.TriggerSource);

        // The root's move to Running is queued (FDW-9639); its children's records follow it in the same writer.
        await _records.RootRunning(request.ExecutionId, cancellationToken).ConfigureAwait(false);

        // The run's organization is that of the pipelines it runs: a node has no owner of its own (FDW-5986).
        var orgId = await OrchestrationOwningOrg.Of(rootNode, _pipelines, _logger, request.ExecutionId, cancellationToken).ConfigureAwait(false);
        await _broadcaster.BroadcastStatusChange(rootNode.Name, request.ExecutionId, "Running", orgId: orgId, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        // The root inherits from the server defaults, read now from their provider; a run cannot start without them.
        var rootPolicyResult = await _policyResolver.ResolveForRootNode(rootNode, cancellationToken).ConfigureAwait(false);
        if (!rootPolicyResult.HasSucceeded(out var rootPolicyResultValue) || rootPolicyResultValue is not { } rootPolicy)
        {
            await CompleteRootExecution(
                request,
                nodeName: rootNode.Name,
                rootPolicyResult.Caused(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.RootPolicyUnresolved(_logger, request.ExecutionId, rootPolicyResult.NoValueReason().Message)).PassUp(),
                orgId).ConfigureAwait(false);
            return;
        }

        // Recursive execution.
        var outcome = await ExecuteNode(
            rootNode, rootPolicy, request.ExecutionId, new RunScope(request.TenantId, request.RunRoles), cancellationToken)
            .ConfigureAwait(false);

        OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.NodeExecutionCompleted(
            _logger, rootNode.Name, request.ExecutionId, StatusOf(EndStateOf(outcome)));

        await CompleteRootExecution(request, rootNode.Name, outcome, orgId).ConfigureAwait(false);
    }

    /// <summary>
    /// Recursively executes a node:
    /// - If CanHostPipelines: run pipeline memberships in parallel (leaf behavior).
    /// - Else: run children sequentially in Ordinal order, applying failure policies (branch behavior).
    /// Stage-level nodes additionally wrap their children in IResiliencyExecutor.
    /// </summary>
    /// <returns>
    /// How the node ended (FDW-6065): a success; the first failure of a child; or a cancel, when a child was cancelled or the run was cancelled before the next
    /// child started, unless a child failed first.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ExecuteNode(
        IOrchestrationNodeImplementationConfiguration node,
        ExecutionPolicySnapshot effectivePolicy,
        Guid parentExecutionItemId,
        RunScope scope,
        CancellationToken cancellationToken)
    {
        var nodeType = OrchestrationNodeTypes.ById(node.NodeTypeId);

        if (nodeType.CanHostPipelines)
        {
            // Leaf: execute pipeline memberships.
            return await ExecuteLeafNode(node, effectivePolicy, parentExecutionItemId, scope, cancellationToken)
                .ConfigureAwait(false);
        }

        // Branch: execute children sequentially. The first failure is the node's; with none, what stopped the loop early (a cancel, or a child that could not
        // be tracked) ends the node with it.
        var failed = Result.Succeeded();
        var stopped = Result.Succeeded();
        var children = node.Children.OrderBy(c => c.Ordinal).ToList();

        foreach (var child in children)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                stopped = Cancelled.From(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.NodeRunCancelled(_logger, node.Name, parentExecutionItemId));
                break;
            }

            var childPolicy = _policyResolver.ResolveForNode(child, effectivePolicy);

            // Create a tracking item for this child.
            // A child belongs to its parent's tenant, so it states none of its own.
            var childItemResult = await _tracker.CreateItem(
                ExecutionItemTypes.ByName(nodeType.Name),
                child.Name,
                tenantId: null,
                subjectId: null,
                dueAt: null,
                parentId: parentExecutionItemId,
                correlationId: parentExecutionItemId.ToString("N"),
                triggerSource: $"Node:{node.Name}",
                cancellationToken: cancellationToken).ConfigureAwait(false);

            if (!childItemResult.HasSucceeded(out var childItemResultValue) || childItemResultValue is null)
            {
                // A tracking item answered with no value is not a child that can run: the node fails with the missing value, never as if nothing stopped it.
                stopped = childItemResult.IsNone
                    ? childItemResult.Caused(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.NodeFailed(_logger, parentExecutionItemId)).WithoutValue()
                    : childItemResult.PassUp();
                break;
            }

            var childItem = childItemResultValue;
            await _records.ChildRunning(childItem.Id, cancellationToken).ConfigureAwait(false);

            OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.ChildNodeExecutionStarted(_logger, child.Name, child.Ordinal, childItem.Id);

            var childOutcome = await ExecuteChildNode(child, childPolicy, parentExecutionItemId, childItem.Id, scope, cancellationToken)
                .ConfigureAwait(false);

            // Why None: the child's record is closed after a cancel too; the queued close is written with none, and None here never ends the wait for room early.
            // The child ends in the state its outcome names (FDW-6065): a cancelled child is Cancelled, never Failed.
            await _records.ChildEnded(childItem.Id, childOutcome, CancellationToken.None).ConfigureAwait(false);

            if (childOutcome.IsFailure)
            {
                OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.ChildNodeExecutionFailed(_logger, child.Name, child.Ordinal, parentExecutionItemId);
                failed = FirstRefusal(failed, childOutcome);

                if (ShouldHaltOnChildFailure(effectivePolicy, child))
                {
                    OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.HaltingDueToPolicy(
                        _logger, GetHaltPolicy(effectivePolicy, child), node.Name, parentExecutionItemId);
                    break;
                }

                // Continue: mark degraded but keep running remaining siblings.
                continue;
            }

            // A child that neither succeeded nor failed was cancelled: it is passed up whole and the node ends with it (FDW-6065).
            if (!childOutcome.IsSuccess)
            {
                return FirstRefusal(failed, childOutcome);
            }
        }

        if (!failed.IsSuccess)
        {
            return failed;
        }

        if (!stopped.IsSuccess)
        {
            return stopped;
        }

        return Result.Succeeded();
    }

    // A node ends with the first refusal of its children. A later one stays in its own child's record.
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(held))]
    [ReturnsCodesOfArgument(nameof(next))]
    private static Result FirstRefusal(Result held, Result next) => held.IsSuccess ? next : held;

    /// <summary>
    /// Executes a single child node, optionally wrapped in IResiliencyExecutor for Stage-band nodes.
    /// Extracted from ExecuteNode to satisfy FDW006 (60-line method limit).
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ExecuteChildNode(
        OrchestrationNodeImplementationConfiguration child,
        ExecutionPolicySnapshot childPolicy,
        Guid parentExecutionItemId,
        Guid childItemId,
        RunScope scope,
        CancellationToken cancellationToken)
    {
        if (child.NodeTypeId == StageNodeTypeId && childPolicy.ResiliencyPolicyId.HasValue)
        {
            var resiliencyCtx = new ResiliencyExecutionContext
            {
                ExecutionId = parentExecutionItemId,
                StageId = childItemId
            };

            // The stage's outcome goes to the resiliency policy whole (FDW-6065): a failure is retried, a cancelled stage is not, and a cancel passes up as cancelled.
            return await _resiliencyExecutor.Execute(
                childPolicy.ResiliencyPolicyId,
                async ct =>
                {
                    var nodeOutcome = await ExecuteNode(child, childPolicy, childItemId, scope, ct).ConfigureAwait(false);
                    return nodeOutcome.IsFailure
                        ? nodeOutcome.Caused(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.NodeFailed(_logger, childItemId))
                        : nodeOutcome;
                },
                resiliencyCtx,
                cancellationToken).ConfigureAwait(false);
        }

        return await ExecuteNode(child, childPolicy, childItemId, scope, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a leaf node by running its pipeline memberships as their prerequisites allow,
    /// never more than MaxParallelPipelines in the effective policy at once.
    /// </summary>
    [ReturnsResultCodes(20815, 41001)]
    [ReturnsResultCodeRange(31013, 31014)]
    private async Task<Result> ExecuteLeafNode(
        IOrchestrationNodeImplementationConfiguration node,
        ExecutionPolicySnapshot effectivePolicy,
        Guid parentExecutionItemId,
        RunScope scope,
        CancellationToken cancellationToken)
    {
        if (node.PipelineMemberships.Count == 0)
        {
            return Result.Succeeded();
        }

        if (scope.TenantId is not { } tenantId)
        {
            return Failure.From(PipelineRunStartLog<OrchestrationNodeOrchestrator>.OrchestrationHasNoTenant(_logger, node.Name));
        }

        return await PipelinePrerequisiteScheduler.Execute(
            _logger,
            node.Name,
            node.PipelineMemberships.OrderBy(p => p.Ordinal).Select(p => p.PipelineId).ToList(),
            node.PipelinePrerequisites,
            effectivePolicy.MaxParallelPipelines,
            (pipelineId, ct) => RunPipeline(node, pipelineId, parentExecutionItemId, tenantId, scope, ct),
            cancellationToken).ConfigureAwait(false);
    }

    // Started under this node's execution item: its child, in its tenant, with its correlation, acting with its roles.
    // How the pipeline's run ended, whole (FDW-6065): a cancelled run reaches the node as cancelled, not as a failure.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RunPipeline(
        IOrchestrationNodeImplementationConfiguration node,
        Guid pipelineId,
        Guid parentExecutionItemId,
        Guid tenantId,
        RunScope scope,
        CancellationToken cancellationToken)
    {
        var started = await _starter.Start(
            new PipelineRunStart
            {
                ParentExecutionId = parentExecutionItemId,
                PipelineId = pipelineId,
                TenantId = tenantId,
                RunRoles = scope.RunRoles,
                TriggerSource = $"Node:{node.Name}",
                Parameters = [],
                AwaitCompletion = true
            }, cancellationToken).ConfigureAwait(false);
        if (!started.HasSucceeded(out var startedValue))
        {
            return started.PassUp();
        }

        OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.PipelineDispatched(_logger, node.Name, pipelineId, startedValue);

        var ended = await _starter.Await(startedValue, cancellationToken).ConfigureAwait(false);
        OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.PipelineCompletionReceived(_logger, startedValue, ended.IsSuccess);
        return ended;
    }

    /// <summary>
    /// Determines whether execution should halt after a child node failure,
    /// based on which failure policy is applicable at the current parent level.
    /// </summary>
    private static bool ShouldHaltOnChildFailure(
        ExecutionPolicySnapshot parentPolicy,
        OrchestrationNodeImplementationConfiguration failedChild)
    {
        var nodeType = OrchestrationNodeTypes.ById(failedChild.NodeTypeId);
        if (nodeType.Name.Equals("Step", StringComparison.Ordinal) ||
            nodeType.CanHostPipelines)
        {
            return string.Equals(parentPolicy.StepFailurePolicy, "HaltStage", StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(parentPolicy.StageFailurePolicy, "HaltProject", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns the name of the halting policy for logging purposes.</summary>
    private static string GetHaltPolicy(
        ExecutionPolicySnapshot parentPolicy,
        OrchestrationNodeImplementationConfiguration failedChild)
    {
        var nodeType = OrchestrationNodeTypes.ById(failedChild.NodeTypeId);
        return (nodeType.Name.Equals("Step", StringComparison.Ordinal) || nodeType.CanHostPipelines)
            ? parentPolicy.StepFailurePolicy
            : parentPolicy.StageFailurePolicy;
    }

    // The state an orchestration item ends in is the one its outcome names (FDW-6065): a success ends Completed, a failure Failed, and a cancel (a cancelled pipeline,
    // or a run cancelled before its next child) Cancelled, never Failed.
    internal static IExecutionStateType EndStateOf(Result outcome) =>
        outcome.IsSuccess ? ExecutionStateTypes.Completed : outcome.IsFailure ? ExecutionStateTypes.Failed : ExecutionStateTypes.Cancelled;

    // The code and the broadcast status of an ended item: Succeeded, Failed or Cancelled.
    internal static string StatusOf(IExecutionStateType end) => end.IsSuccess ? "Succeeded" : end.Name;

    /// <summary>Completes the root execution item in its end state and broadcasts final status.</summary>
    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    private async Task CompleteRootExecution(
        OrchestrationNodeExecutionRequest request,
        string nodeName,
        Result outcome,
        Guid? orgId)
    {
        // Why None: the root record is closed however the node ended, a cancel included, and this method has no token to pass.
        await _records.RootEnded(request.ExecutionId, outcome, CancellationToken.None).ConfigureAwait(false);

        // Why drained before the broadcast (FDW-9639): whoever is told the run ended reads its records, so every node record the run queued is written first. The
        // drain limit the orchestration type declares ends the wait; None, because the run's end is written however the run ended.
        _ = await _writers.Drain(CancellationToken.None).ConfigureAwait(false);

        await _broadcaster.BroadcastStatusChange(
            nodeName, request.ExecutionId, StatusOf(EndStateOf(outcome)), orgId: orgId)
            .ConfigureAwait(false);
    }

    // What a started pipeline belongs to: the tenant of the orchestration run and the roles it acts with.
    private sealed record RunScope(Guid? TenantId, IReadOnlyList<string> RunRoles);
}
