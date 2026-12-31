using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Projects.Logging;

/// <summary>
/// MessageLogging for OrchestrationNode orchestrator operations.
/// EventId range: 8180-8199.
/// </summary>
/// <remarks>
/// Replaces <see cref="ProjectOrchestratorLog{T}"/> (v1). ProjectOrchestratorLog is preserved as an
/// [Obsolete] alias during the transition release.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PROJECTS")]
public static partial class OrchestrationNodeOrchestratorLog<T>
{
    // ═══════════════════════════════════════════════════════════════════════════
    // Background Service Lifecycle (8180-8183)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>Logs when the orchestrator background service starts.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Information,
        Message = "OrchestrationNode orchestrator background service started")]
    public static partial IGenericMessage OrchestratorStarted(ILogger<T> logger);

    /// <summary>Logs when the orchestrator background service is stopping.</summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information,
        Message = "OrchestrationNode orchestrator background service stopping, draining queue")]
    public static partial IGenericMessage OrchestratorStopping(ILogger<T> logger);

    /// <summary>Logs when an execution item is not found in the tracker.</summary>
    [MessageLogging(EventId = 31004, Level = LogLevel.Error,
        Message = "OrchestrationNode execution item not found: executionItemId={executionItemId}", ClientMessage = "OrchestrationNode execution item not found: executionItemId={executionItemId}")]
    public static partial IGenericMessage ExecutionItemNotFound(ILogger<T> logger, Guid executionItemId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Node Execution (8184-8187)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>Logs when a node execution starts.</summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Information,
        Message = "Node execution started: '{nodeName}' (NodeType: {nodeType}, ExecutionId: {executionId}, Trigger: {triggerSource})")]
    public static partial IGenericMessage NodeExecutionStarted(
        ILogger<T> logger, string nodeName, string nodeType, Guid executionId, string triggerSource);

    /// <summary>Logs when a node execution completes (success or failure).</summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Information,
        Message = "Node execution completed: '{nodeName}' (ExecutionId: {executionId}, Status: {status})")]
    public static partial IGenericMessage NodeExecutionCompleted(
        ILogger<T> logger, string nodeName, Guid executionId, string status);

    /// <summary>Logs when a node is not found in configuration.</summary>
    [MessageLogging(EventId = 31005, Level = LogLevel.Error,
        Message = "OrchestrationNode not found: Id='{nodeId}' — cannot execute", ClientMessage = "OrchestrationNode not found: Id='{nodeId}' — cannot execute")]
    public static partial IGenericMessage NodeNotFound(ILogger<T> logger, Guid nodeId);

    /// <summary>Logs that the node's configuration could not be read, so the run cannot start (FDW-8952).</summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error,
        Message = "OrchestrationNode could not be read: Id='{nodeId}' ({reason}) — cannot execute", ClientMessage = "OrchestrationNode could not be read: Id='{nodeId}' — cannot execute")]
    public static partial IGenericMessage NodeNotRead(ILogger<T> logger, Guid nodeId, string reason);

    /// <summary>A run cannot start: its root node's policy inherits from the server defaults, which could not be read (FDW-3580).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="executionId">The run that does not start.</param>
    /// <param name="reason">Why the server defaults could not be read.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61003, Level = LogLevel.Error,
        Message = "Run {executionId} does not start: its root policy inherits from the server defaults, which could not be read: {reason}", ClientMessage = "Run {executionId} does not start: its root policy inherits from the server defaults, which could not be read")]
    public static partial IGenericMessage RootPolicyUnresolved(ILogger<T> logger, Guid executionId, string reason);

    /// <summary>Logs when an unhandled exception occurs in the orchestrator.</summary>
    [MessageLogging(EventId = 91009, Level = LogLevel.Error,
        Message = "Unhandled exception in orchestrator for '{nodeName}' (ExecutionId: {executionId})", ClientMessage = "Unhandled exception in orchestrator for '{nodeName}' (ExecutionId: {executionId})")]
    public static partial IGenericMessage OrchestratorException(
        ILogger<T> logger, Exception exception, string nodeName, Guid executionId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Child Node Execution (8188-8191)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>Logs when a branch child node execution starts.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information,
        Message = "Child node execution started: '{nodeName}' (Ordinal: {ordinal}, ExecutionId: {executionId})")]
    public static partial IGenericMessage ChildNodeExecutionStarted(
        ILogger<T> logger, string nodeName, int ordinal, Guid executionId);

    /// <summary>Logs when a branch child node execution fails.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error,
        Message = "Child node execution failed: '{nodeName}' (Ordinal: {ordinal}, ExecutionId: {executionId})", ClientMessage = "Child node execution failed: '{nodeName}' (Ordinal: {ordinal}, ExecutionId: {executionId})")]
    public static partial IGenericMessage ChildNodeExecutionFailed(
        ILogger<T> logger, string nodeName, int ordinal, Guid executionId);

    /// <summary>Logs when a leaf node (CanHostPipelines) step execution starts.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information,
        Message = "Leaf node pipeline execution started: '{nodeName}' (Ordinal: {ordinal}, ExecutionId: {executionId})")]
    public static partial IGenericMessage LeafNodeExecutionStarted(
        ILogger<T> logger, string nodeName, int ordinal, Guid executionId);

    /// <summary>Logs when a leaf node execution fails.</summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Error,
        Message = "Leaf node pipeline execution failed: '{nodeName}' (Ordinal: {ordinal}, ExecutionId: {executionId})", ClientMessage = "Leaf node pipeline execution failed: '{nodeName}' (Ordinal: {ordinal}, ExecutionId: {executionId})")]
    public static partial IGenericMessage LeafNodeExecutionFailed(
        ILogger<T> logger, string nodeName, int ordinal, Guid executionId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Pipeline Dispatch (8192-8195)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>Logs when a pipeline is dispatched to the execution queue from a leaf node.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information,
        Message = "Pipeline dispatched from node '{nodeName}': pipelineId={pipelineId}, childExecutionId={childExecutionId}")]
    public static partial IGenericMessage PipelineDispatched(
        ILogger<T> logger, string nodeName, Guid pipelineId, Guid childExecutionId);

    /// <summary>Logs when a pipeline completion signal is received by the orchestrator.</summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information,
        Message = "Pipeline completion signal received: executionId={executionId}, succeeded={succeeded}")]
    public static partial IGenericMessage PipelineCompletionReceived(
        ILogger<T> logger, Guid executionId, bool succeeded);

    /// <summary>Logs when a completion signal was not received within the expected window.</summary>
    [MessageLogging(EventId = 81001, Level = LogLevel.Warning,
        Message = "Completion signal timeout or cancellation for executionId={executionId}", ClientMessage = "Completion signal timeout or cancellation for executionId={executionId}")]
    public static partial IGenericMessage CompletionSignalTimeout(ILogger<T> logger, Guid executionId);

    /// <summary>Logs when a completion signal is resolved by the signaler.</summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Trace,
        Message = "Completion signal resolved: executionId={executionId}")]
    public static partial IGenericMessage CompletionSignalReceived(ILogger<T> logger, Guid executionId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Policy (8196-8199)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>Logs when execution is halted due to a failure policy.</summary>
    [MessageLogging(EventId = 41005, Level = LogLevel.Warning,
        Message = "Halting execution due to policy '{policy}' at '{level}' (ExecutionId: {executionId})", ClientMessage = "Halting execution due to policy '{policy}' at '{level}' (ExecutionId: {executionId})")]
    public static partial IGenericMessage HaltingDueToPolicy(
        ILogger<T> logger, string policy, string level, Guid executionId);

    /// <summary>Logs that a pipeline was not started because a pipeline it needs did not succeed.</summary>
    [MessageLogging(EventId = 41010, Level = LogLevel.Warning,
        Message = "Pipeline '{pipelineId}' in node '{nodeName}' was not started: its prerequisite pipeline '{prerequisitePipelineId}' did not succeed", ClientMessage = "Pipeline '{pipelineId}' in node '{nodeName}' was not started: its prerequisite pipeline '{prerequisitePipelineId}' did not succeed")]
    public static partial IGenericMessage PipelineNotStartedPrerequisiteNotMet(
        ILogger<T> logger, string nodeName, Guid pipelineId, Guid prerequisitePipelineId);

    /// <summary>Logs that a prerequisite names a pipeline that is not a member of the node being run.</summary>
    [MessageLogging(EventId = 31013, Level = LogLevel.Error,
        Message = "Node '{nodeName}' cannot run: pipeline '{pipelineId}' has a prerequisite on '{prerequisitePipelineId}', and one of the two is not a member of the node", ClientMessage = "Node '{nodeName}' cannot run: pipeline '{pipelineId}' has a prerequisite on '{prerequisitePipelineId}', and one of the two is not a member of the node")]
    public static partial IGenericMessage PrerequisiteOutsideNode(
        ILogger<T> logger, string nodeName, Guid pipelineId, Guid prerequisitePipelineId);

    /// <summary>Logs that the effective maximum number of parallel pipelines is not a positive number.</summary>
    [MessageLogging(EventId = 31014, Level = LogLevel.Error,
        Message = "Node '{nodeName}' cannot run: the maximum number of parallel pipelines is {maxParallelPipelines}, and it must be at least 1", ClientMessage = "Node '{nodeName}' cannot run: the maximum number of parallel pipelines is {maxParallelPipelines}, and it must be at least 1")]
    public static partial IGenericMessage MaxParallelPipelinesInvalid(
        ILogger<T> logger, string nodeName, int maxParallelPipelines);

    /// <summary>
    /// Logs a node whose run was cancelled before its next child started (FDW-6065). A cancel is not a failure: the node ends cancelled, a band 1 line.
    /// </summary>
    [MessageLogging(EventId = 11030, Level = LogLevel.Information,
        Message = "Node '{nodeName}' under executionItemId={executionItemId} was cancelled before its next child started")]
    public static partial IGenericMessage NodeRunCancelled(ILogger<T> logger, string nodeName, Guid executionItemId);

    /// <summary>Logs when a node fails after all children have been attempted.</summary>
    [MessageLogging(EventId = 91003, Level = LogLevel.Error,
        Message = "Node failed: executionItemId={executionItemId}", ClientMessage = "Node failed: executionItemId={executionItemId}")]
    public static partial IGenericMessage NodeFailed(ILogger<T> logger, Guid executionItemId);

    /// <summary>Logs when a queued orchestration run is cancelled by host shutdown (a clean, expected exit).</summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Debug,
        Message = "Orchestration run cancelled during host shutdown: rootNodeId={rootNodeId}, executionId={executionId}")]
    public static partial IGenericMessage OrchestratorCancelledDuringShutdown(
        ILogger<T> logger,
        Exception ex,
        string rootNodeId,
        Guid executionId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Non-Fatal Lifecycle Warnings (91004-91007)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when the root TransitionState call fails. Non-fatal — orchestration continues.
    /// </summary>
    [MessageLogging(EventId = 91004, Level = LogLevel.Warning,
        Message = "Root TransitionState failed for execution {executionId}: {message}", ClientMessage = "Root TransitionState failed for execution {executionId}")]
    public static partial IGenericMessage RootTransitionStateFailed(ILogger<T> logger, Guid executionId, string? message);

    /// <summary>
    /// Logs when a child TransitionState call fails. Non-fatal — child execution continues.
    /// </summary>
    [MessageLogging(EventId = 91005, Level = LogLevel.Warning,
        Message = "Child TransitionState failed for execution item {childItemId}: {message}", ClientMessage = "Child TransitionState failed for execution item {childItemId}")]
    public static partial IGenericMessage ChildTransitionStateFailed(ILogger<T> logger, Guid childItemId, string? message);

    /// <summary>
    /// Logs when a child Complete call fails. Non-fatal — orchestration continues.
    /// </summary>
    [MessageLogging(EventId = 91006, Level = LogLevel.Warning,
        Message = "Child Complete failed for execution item {childItemId}: {message}", ClientMessage = "Child Complete failed for execution item {childItemId}")]
    public static partial IGenericMessage ChildCompleteFailed(ILogger<T> logger, Guid childItemId, string? message);

    /// <summary>
    /// Logs when the root Complete call fails. Non-fatal — broadcast still occurs.
    /// </summary>
    [MessageLogging(EventId = 91007, Level = LogLevel.Warning,
        Message = "Root Complete failed for execution {executionId}: {message}", ClientMessage = "Root Complete failed for execution {executionId}")]
    public static partial IGenericMessage RootCompleteFailed(ILogger<T> logger, Guid executionId, string? message);

    // ═══════════════════════════════════════════════════════════════════════════
    // The organization a run's own broadcasts are addressed to (FDW-5986)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>Logs that a run's status broadcasts state no organization because its node runs no pipeline.</summary>
    [MessageLogging(EventId = 11332, Level = LogLevel.Trace,
        Message = "Orchestration run {executionId} of node '{nodeName}' runs no pipeline, so its status broadcasts state no organization and reach only its own groups")]
    public static partial IGenericMessage RunOrganizationNoPipeline(ILogger<T> logger, Guid executionId, string nodeName);

    /// <summary>Logs that a run's status broadcasts state no organization because none of its pipelines states one.</summary>
    [MessageLogging(EventId = 11333, Level = LogLevel.Trace,
        Message = "Orchestration run {executionId} of node '{nodeName}': none of its {pipelineCount} pipeline(s) states an organization, so its status broadcasts reach only its own groups")]
    public static partial IGenericMessage RunOrganizationNoneStated(ILogger<T> logger, Guid executionId, string nodeName, int pipelineCount);

    /// <summary>Logs that a run's status broadcasts state no organization because its pipelines belong to more than one, and none is chosen.</summary>
    [MessageLogging(EventId = 11334, Level = LogLevel.Trace,
        Message = "Orchestration run {executionId} of node '{nodeName}': its pipelines belong to {organizationCount} organizations, so none is chosen and its status broadcasts reach only its own groups")]
    public static partial IGenericMessage RunOrganizationSeveral(ILogger<T> logger, Guid executionId, string nodeName, int organizationCount);

    /// <summary>Logs that a run's status broadcasts state no organization because one of its pipelines could not be read.</summary>
    [MessageLogging(EventId = 41012, Level = LogLevel.Warning,
        Message = "Orchestration run {executionId} of node '{nodeName}': pipeline {pipelineId} could not be read ({message}), so its status broadcasts state no organization and reach only its own groups", ClientMessage = "Orchestration run {executionId} of node '{nodeName}': pipeline {pipelineId} could not be read, so its status broadcasts state no organization and reach only its own groups")]
    public static partial IGenericMessage RunOrganizationPipelineNotRead(ILogger<T> logger, Guid executionId, string nodeName, Guid pipelineId, string? message);

    /// <summary>
    /// Logs that a background node execution's DI scope was elevated to the system authentication
    /// context, which reads across every tenant.
    /// </summary>
    /// <remarks>
    /// Under system elevation the tenant is never enforced — this line says which tenant the run
    /// BELONGS to, never which rows it can reach. It is also the tenant the rows the run writes
    /// default to (FDW-825); a run with no tenant writes into the default tenant.
    /// </remarks>
    [MessageLogging(EventId = 11027, Level = LogLevel.Information,
        Message = "Node execution {executionId} (tenant {tenantId}) elevated to the system authentication context; reads are not tenant-scoped")]
    public static partial IGenericMessage ExecutionElevatedToSystemContext(ILogger<T> logger, Guid executionId, Guid? tenantId);
}
