using System;
using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Operations.Logging;

/// <summary>
/// MessageLogging for Operations execution tracking.
/// EventId range: 7700-7799
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("OPERATIONS")]
public static partial class OperationsLog<T>
{
    // =============================================================================
    // Execution Item Events (7700-7719)
    // =============================================================================

    /// <summary>
    /// Logs when an execution item is not found.
    /// </summary>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "Execution item '{executionItemId}' not found", ClientMessage = "Execution item '{executionItemId}' not found")]
    public static partial IGenericMessage ExecutionItemNotFound(ILogger<T> logger, Guid executionItemId);

    /// <summary>
    /// Logs when an execution item is created.
    /// </summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Information, Message = "Created execution item '{name}' ({itemType}) with ID {executionItemId}")]
    public static partial IGenericMessage ExecutionItemCreated(ILogger<T> logger, Guid executionItemId, string name, string itemType);

    /// <summary>
    /// Logs when an invalid state transition is attempted.
    /// </summary>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning, Message = "Invalid state transition from '{currentState}' to '{newState}' for item '{executionItemId}'", ClientMessage = "Invalid state transition from '{currentState}' to '{newState}' for item '{executionItemId}'")]
    public static partial IGenericMessage InvalidStateTransition(ILogger<T> logger, Guid executionItemId, string currentState, string newState);

    /// <summary>
    /// Logs when an execution item is asked to end in a state that does not end an execution (FDW-3787).
    /// </summary>
    [MessageLogging(EventId = 41004, Level = LogLevel.Warning, Message = "Execution item '{executionItemId}' cannot be closed in state '{state}': it is not a terminal state", ClientMessage = "Execution item '{executionItemId}' cannot be closed in state '{state}': it is not a terminal state")]
    public static partial IGenericMessage StateIsNotTerminal(ILogger<T> logger, Guid executionItemId, string state);

    /// <summary>
    /// Logs when a state transition is recorded.
    /// </summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Debug, Message = "State transition recorded: {executionItemId} {previousState} -> {newState}")]
    public static partial IGenericMessage StateTransitionRecorded(ILogger<T> logger, Guid executionItemId, string previousState, string newState);

    /// <summary>
    /// Logs when attempting to modify an already completed item.
    /// </summary>
    [MessageLogging(EventId = 41001, Level = LogLevel.Warning, Message = "Execution item '{executionItemId}' is already in terminal state '{state}'", ClientMessage = "Execution item '{executionItemId}' is already in terminal state '{state}'")]
    public static partial IGenericMessage ExecutionItemAlreadyCompleted(ILogger<T> logger, Guid executionItemId, string state);

    /// <summary>
    /// Logs when execution item name is required but not provided.
    /// </summary>
    [MessageLogging(EventId = 21000, Level = LogLevel.Error, Message = "Execution item name is required", ClientMessage = "Execution item name is required")]
    public static partial IGenericMessage ExecutionItemNameRequired(ILogger<T> logger);

    /// <summary>
    /// Logs when a root execution item is created without the tenant it runs for.
    /// </summary>
    [MessageLogging(EventId = 21004, Level = LogLevel.Error, Message = "Execution item '{name}' was not given the tenant it runs for",
        ClientMessage = "The run has no tenant: your sign-in states none and the request states none. State the tenant the run belongs to, or sign in to a tenant.")]
    public static partial IGenericMessage ExecutionTenantRequired(ILogger<T> logger, string name);

    /// <summary>
    /// Logs when a child execution item states a tenant other than its parent's.
    /// </summary>
    [MessageLogging(EventId = 21005, Level = LogLevel.Error, Message = "Execution item '{name}' states tenant '{tenantId}' but its parent '{parentId}' belongs to tenant '{parentTenantId}'", ClientMessage = "Execution item '{name}' states tenant '{tenantId}' but its parent '{parentId}' belongs to tenant '{parentTenantId}'")]
    public static partial IGenericMessage ExecutionTenantDiffersFromParent(ILogger<T> logger, string name, Guid tenantId, Guid parentId, Guid parentTenantId);

    /// <summary>
    /// Logs when a caller creates an execution item for a tenant it does not act in.
    /// </summary>
    [MessageLogging(EventId = 21006, Level = LogLevel.Error, Message = "Execution item '{name}' states tenant '{tenantId}', which is not a tenant the caller acts in",
        ClientMessage = "The run's tenant is not one you act in. State a tenant you act in, or sign in to that tenant.")]
    public static partial IGenericMessage ExecutionTenantNotCallers(ILogger<T> logger, string name, Guid tenantId);

    /// <summary>
    /// Logs when an execution item states the empty tenant (FDW-7989): an item belongs to a tenant, and no tenant is assumed in place of the one missing.
    /// </summary>
    [MessageLogging(EventId = 21007, Level = LogLevel.Error, Message = "Execution item '{name}' states the empty tenant; an execution item is recorded only in the tenant it runs for",
        ClientMessage = "The run's tenant is the empty tenant (00000000-0000-0000-0000-000000000000), which is no tenant. State a real tenant for the run, or sign in to a tenant.")]
    public static partial IGenericMessage ExecutionTenantEmpty(ILogger<T> logger, string name);

    /// <summary>
    /// Logs when an execution item would be recorded under a parent that was recorded with the empty tenant (FDW-7989): its tenant is not guessed, so
    /// nothing new is recorded under it.
    /// </summary>
    /// <remarks>
    /// Internal (9), not Validation: no caller states the parent's tenant. The item was recorded so by a host's trigger before 1.7.0, so it is the host
    /// owner's to correct, and a route that reaches it answers 500, never a 400 that tells a caller to change a request it cannot change.
    /// </remarks>
    [MessageLogging(EventId = 91003, Level = LogLevel.Error, Message = "Execution item '{name}' is not recorded under '{parentId}': that item was recorded without a tenant, so its run must be triggered again", ClientMessage = "Execution item '{name}' is not recorded under '{parentId}': that item was recorded without a tenant, so its run must be triggered again")]
    public static partial IGenericMessage ExecutionParentHasNoTenant(ILogger<T> logger, string name, Guid parentId);

    /// <summary>
    /// Logs that the store the execution tracker reads and writes was never named by the host.
    /// </summary>
    /// <remarks>
    /// Category 6 rather than 9: nothing has gone wrong internally, the host simply never named an
    /// operational store. Reported per call rather than at registration, because every host registers
    /// the Operations option as part of the platform bootstrap whether or not it ever tracks an execution
    /// - refusing to start those hosts is what this event exists to avoid.
    /// </remarks>
    [MessageLogging(EventId = 61000, Level = LogLevel.Error, Message = "The host names no operational store: its PipelineRuns row (hst.PipelineRuns, named for the host) is missing, so executions cannot be tracked or the audit written", ClientMessage = "The host names no operational store: its PipelineRuns row (hst.PipelineRuns, named for the host) is missing, so executions cannot be tracked or the audit written")]
    public static partial IGenericMessage OperationalConnectionNotSet(ILogger<T> logger);

    /// <summary>
    /// Logs when persisting an execution item fails.
    /// </summary>
    [MessageLogging(EventId = 71000, Level = LogLevel.Error, Message = "Failed to persist execution item '{executionItemId}': {errorMessage}", ClientMessage = "Failed to persist execution item '{executionItemId}'")]
    public static partial IGenericMessage ExecutionItemPersistFailed(ILogger<T> logger, Guid executionItemId, string errorMessage);

    /// <summary>
    /// Logs when the last event sequence number of an execution item cannot be read (FDW-4945): the event is not written, because a
    /// guessed number could repeat one the item already holds.
    /// </summary>
    [MessageLogging(EventId = 71005, Level = LogLevel.Error, Message = "The last event sequence number of execution item '{executionItemId}' could not be read; no event is written with a guessed number", ClientMessage = "The last event sequence number of execution item '{executionItemId}' could not be read; no event is written with a guessed number")]
    public static partial IGenericMessage EventSequenceUnread(ILogger<T> logger, Guid executionItemId);

    /// <summary>
    /// Logs when an execution item is completed successfully.
    /// </summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Information, Message = "Execution item '{executionItemId}' completed successfully")]
    public static partial IGenericMessage ExecutionItemCompletedSuccess(ILogger<T> logger, Guid executionItemId);

    /// <summary>
    /// Logs when an execution item fails.
    /// </summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error, Message = "Execution item '{executionItemId}' failed: {resultCode}", ClientMessage = "Execution item '{executionItemId}' failed: {resultCode}")]
    public static partial IGenericMessage ExecutionItemCompletedFailure(ILogger<T> logger, Guid executionItemId, string? resultCode);

    /// <summary>
    /// Logs when an event is recorded for an execution item.
    /// </summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Debug, Message = "Event '{eventType}' recorded for execution item '{executionItemId}'")]
    public static partial IGenericMessage EventRecorded(ILogger<T> logger, Guid executionItemId, string eventType);

    /// <summary>
    /// Logs when parent execution item validation fails.
    /// </summary>
    [MessageLogging(EventId = 31001, Level = LogLevel.Error, Message = "Parent execution item '{parentId}' not found for child '{childName}'", ClientMessage = "Parent execution item '{parentId}' not found for child '{childName}'")]
    public static partial IGenericMessage ParentExecutionItemNotFound(ILogger<T> logger, Guid parentId, string childName);

    /// <summary>
    /// Logs when containment validation fails.
    /// </summary>
    [MessageLogging(EventId = 41002, Level = LogLevel.Error, Message = "'{parentType}' cannot contain '{childType}' - invalid hierarchy", ClientMessage = "'{parentType}' cannot contain '{childType}' - invalid hierarchy")]
    public static partial IGenericMessage InvalidContainment(ILogger<T> logger, string parentType, string childType);

    // =============================================================================
    // Escalation Events (7720-7739)
    // =============================================================================

    /// <summary>
    /// Logs when an escalation is triggered.
    /// </summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Warning, Message = "Escalation triggered for item '{executionItemId}' at level {level}", ClientMessage = "Escalation triggered for item '{executionItemId}' at level {level}")]
    public static partial IGenericMessage EscalationTriggered(ILogger<T> logger, Guid executionItemId, int level);

    /// <summary>
    /// Logs when escalation is on cooldown.
    /// </summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Information, Message = "Escalation cooldown active for item '{executionItemId}', next escalation at {nextEscalationTime}")]
    public static partial IGenericMessage EscalationCooldownActive(ILogger<T> logger, Guid executionItemId, DateTimeOffset nextEscalationTime);

    /// <summary>
    /// Logs when an escalation policy is not found.
    /// </summary>
    [MessageLogging(EventId = 31002, Level = LogLevel.Warning, Message = "Escalation policy '{policyId}' not found", ClientMessage = "Escalation policy '{policyId}' not found")]
    public static partial IGenericMessage EscalationPolicyNotFound(ILogger<T> logger, Guid policyId);

    /// <summary>
    /// Logs when an escalation level is not defined.
    /// </summary>
    [MessageLogging(EventId = 31003, Level = LogLevel.Error, Message = "Escalation level {level} not defined for policy '{policyId}'", ClientMessage = "Escalation level {level} not defined for policy '{policyId}'")]
    public static partial IGenericMessage EscalationLevelNotDefined(ILogger<T> logger, Guid policyId, int level);

    /// <summary>
    /// Logs when escalation is suppressed.
    /// </summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Information, Message = "Escalation suppressed for item '{executionItemId}' due to override")]
    public static partial IGenericMessage EscalationSuppressed(ILogger<T> logger, Guid executionItemId);

    /// <summary>
    /// Logs when an escalation notification fails.
    /// </summary>
    [MessageLogging(EventId = 71001, Level = LogLevel.Error, Message = "Escalation notification failed for item '{executionItemId}' level {level}: {errorMessage}", ClientMessage = "Escalation notification failed for item '{executionItemId}' level {level}")]
    public static partial IGenericMessage EscalationNotificationFailed(ILogger<T> logger, Guid executionItemId, int level, string errorMessage);

    // =============================================================================
    // Escalation CRUD Events (7726-7739)
    // =============================================================================

    /// <summary>
    /// Logs when fetching an escalation policy.
    /// </summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Debug, Message = "Fetching escalation policy '{policyId}'")]
    public static partial IGenericMessage EscalationFetchingPolicy(ILogger<T> logger, Guid policyId);

    /// <summary>
    /// Logs when listing escalation policies.
    /// </summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Debug, Message = "Listing all escalation policies")]
    public static partial IGenericMessage EscalationListingPolicies(ILogger<T> logger);

    /// <summary>
    /// Logs the count of policies found.
    /// </summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Debug, Message = "Found {count} escalation policies")]
    public static partial IGenericMessage EscalationPoliciesFound(ILogger<T> logger, int count);

    /// <summary>
    /// Logs when creating an escalation policy.
    /// </summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information, Message = "Creating escalation policy '{name}'")]
    public static partial IGenericMessage EscalationCreatingPolicy(ILogger<T> logger, string name);

    /// <summary>
    /// Logs when an escalation policy is created.
    /// </summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Information, Message = "Created escalation policy '{policyId}' ('{name}')")]
    public static partial IGenericMessage EscalationPolicyCreated(ILogger<T> logger, Guid policyId, string name);

    /// <summary>
    /// Logs when updating an escalation policy.
    /// </summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Information, Message = "Updating escalation policy '{policyId}'")]
    public static partial IGenericMessage EscalationUpdatingPolicy(ILogger<T> logger, Guid policyId);

    /// <summary>
    /// Logs when an escalation policy is updated.
    /// </summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Information, Message = "Updated escalation policy '{policyId}'")]
    public static partial IGenericMessage EscalationPolicyUpdated(ILogger<T> logger, Guid policyId);

    /// <summary>
    /// Logs when deleting an escalation policy.
    /// </summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Information, Message = "Deleting escalation policy '{policyId}'")]
    public static partial IGenericMessage EscalationDeletingPolicy(ILogger<T> logger, Guid policyId);

    /// <summary>
    /// Logs when an escalation policy is deleted.
    /// </summary>
    [MessageLogging(EventId = 11014, Level = LogLevel.Information, Message = "Deleted escalation policy '{policyId}'")]
    public static partial IGenericMessage EscalationPolicyDeleted(ILogger<T> logger, Guid policyId);

    /// <summary>
    /// Logs when escalation policy name is required but not provided.
    /// </summary>
    [MessageLogging(EventId = 21001, Level = LogLevel.Error, Message = "Escalation policy name is required", ClientMessage = "Escalation policy name is required")]
    public static partial IGenericMessage EscalationPolicyNameRequired(ILogger<T> logger);

    /// <summary>
    /// Logs when persisting an escalation policy fails.
    /// </summary>
    [MessageLogging(EventId = 71002, Level = LogLevel.Error, Message = "Failed to persist escalation data: {errorMessage}", ClientMessage = "Failed to persist escalation data")]
    public static partial IGenericMessage EscalationPersistFailed(ILogger<T> logger, string errorMessage);

    // =============================================================================
    // Trigger Events (7740-7759)
    // =============================================================================

    /// <summary>
    /// Logs when a trigger is accepted.
    /// </summary>
    [MessageLogging(EventId = 11015, Level = LogLevel.Information, Message = "Trigger accepted for workflow '{workflowName}' with execution ID {executionItemId}")]
    public static partial IGenericMessage TriggerAccepted(ILogger<T> logger, string workflowName, Guid executionItemId);

    /// <summary>
    /// Logs when a trigger is rejected due to concurrent execution.
    /// </summary>
    [MessageLogging(EventId = 41003, Level = LogLevel.Warning, Message = "Trigger rejected for workflow '{workflowName}': concurrent execution already running", ClientMessage = "Trigger rejected for workflow '{workflowName}': concurrent execution already running")]
    public static partial IGenericMessage TriggerRejectedConcurrent(ILogger<T> logger, string workflowName);

    /// <summary>
    /// Logs when trigger validation fails.
    /// </summary>
    [MessageLogging(EventId = 21002, Level = LogLevel.Error, Message = "Trigger validation failed for workflow '{workflowName}': {validationError}", ClientMessage = "Trigger validation failed for workflow '{workflowName}'")]
    public static partial IGenericMessage TriggerValidationFailed(ILogger<T> logger, string workflowName, string validationError);

    /// <summary>
    /// Logs when a trigger is throttled.
    /// </summary>
    [MessageLogging(EventId = 81000, Level = LogLevel.Warning, Message = "Trigger throttled for workflow '{workflowName}', retry after {retryAfter}", ClientMessage = "Trigger throttled for workflow '{workflowName}', retry after {retryAfter}")]
    public static partial IGenericMessage TriggerThrottled(ILogger<T> logger, string workflowName, DateTimeOffset retryAfter);

    // =============================================================================
    // Correlation Events (7760-7769)
    // =============================================================================

    /// <summary>
    /// Logs when correlation ID lookup finds no results.
    /// </summary>
    [MessageLogging(EventId = 11016, Level = LogLevel.Debug, Message = "No execution items found for correlation ID '{correlationId}'")]
    public static partial IGenericMessage CorrelationIdNotFound(ILogger<T> logger, string correlationId);

    /// <summary>
    /// Logs when correlation ID lookup succeeds.
    /// </summary>
    [MessageLogging(EventId = 11017, Level = LogLevel.Debug, Message = "Found {count} execution items for correlation ID '{correlationId}'")]
    public static partial IGenericMessage CorrelationIdFound(ILogger<T> logger, string correlationId, int count);

    // =============================================================================
    // Notification Emission Events (7770-7776)
    // =============================================================================

    /// <summary>
    /// Logs when notification emission is skipped because providers are not configured.
    /// </summary>
    [MessageLogging(EventId = 11018, Level = LogLevel.Debug, Message = "Notification providers not configured for item '{executionItemId}'; skipping emission")]
    public static partial IGenericMessage NotificationsSkippedNotConfigured(ILogger<T> logger, Guid executionItemId);

    /// <summary>
    /// Logs when loading notification rules fails.
    /// </summary>
    [MessageLogging(EventId = 71003, Level = LogLevel.Warning, Message = "Failed to load notification rules for item '{executionItemId}'; skipping emission: {reason}", ClientMessage = "Failed to load notification rules for item '{executionItemId}'; skipping emission")]
    public static partial IGenericMessage NotificationRulesLoadFailed(ILogger<T> logger, Guid executionItemId, string reason);

    /// <summary>
    /// Logs when an ended item has no tenant, so only the platform's notification rules cover it.
    /// </summary>
    [MessageLogging(EventId = 91037, Level = LogLevel.Error, Message = "Execution item '{executionItemId}' ended without a tenant; only the platform's notification rules are sent it", ClientMessage = "Execution item '{executionItemId}' ended without a tenant; only the platform's notification rules are sent it")]
    public static partial IGenericMessage NotificationTenantAbsent(ILogger<T> logger, Guid executionItemId);

    /// <summary>
    /// Logs when the fire that started an ended run cannot be read, so no rule limited to a schedule covers the run.
    /// </summary>
    [MessageLogging(EventId = 71060, Level = LogLevel.Warning, Message = "The schedule fire '{fireItemId}' that started execution item '{executionItemId}' could not be read; the notification rules limited to a schedule are not sent its end", ClientMessage = "The schedule fire '{fireItemId}' that started execution item '{executionItemId}' could not be read; the notification rules limited to a schedule are not sent its end")]
    public static partial IGenericMessage NotificationScheduleUnread(ILogger<T> logger, Guid executionItemId, Guid fireItemId);

    /// <summary>
    /// Logs when a rule references a notification channel that cannot be resolved.
    /// </summary>
    [MessageLogging(EventId = 31004, Level = LogLevel.Warning, Message = "Notification rule '{ruleName}' references unresolved channel '{channelName}'; skipping rule", ClientMessage = "Notification rule '{ruleName}' references unresolved channel '{channelName}'; skipping rule")]
    public static partial IGenericMessage NotificationChannelUnresolved(ILogger<T> logger, string ruleName, string channelName);

    /// <summary>
    /// Logs when a notification is sent successfully.
    /// </summary>
    [MessageLogging(EventId = 11019, Level = LogLevel.Information, Message = "Notification sent for item '{executionItemId}' via rule '{ruleName}' on channel '{channelName}'")]
    public static partial IGenericMessage NotificationSent(ILogger<T> logger, Guid executionItemId, string ruleName, string channelName);

    /// <summary>
    /// Logs that the end of a run was not sent through a rule only a sender that brings recipients or a payload can use.
    /// </summary>
    [MessageLogging(EventId = 11024, Level = LogLevel.Information, Message = "The end of item '{executionItemId}' was not sent via rule '{ruleName}' on channel '{channelName}': the rule names no recipient, or the channel sends only payloads")]
    public static partial IGenericMessage NotificationRuleNotAddressed(ILogger<T> logger, Guid executionItemId, string ruleName, string channelName);

    /// <summary>
    /// Logs when sending a notification fails.
    /// </summary>
    [MessageLogging(EventId = 71004, Level = LogLevel.Warning, Message = "Notification send failed for item '{executionItemId}' via rule '{ruleName}' on channel '{channelName}'", ClientMessage = "Notification send failed for item '{executionItemId}' via rule '{ruleName}' on channel '{channelName}'")]
    public static partial IGenericMessage NotificationSendFailed(ILogger<T> logger, Guid executionItemId, string ruleName, string channelName);

    /// <summary>
    /// Logs when a rule has an invalid severity that does not map to a known priority.
    /// </summary>
    [MessageLogging(EventId = 21003, Level = LogLevel.Warning, Message = "Notification rule '{ruleName}' has invalid severity '{severity}'; skipping rule", ClientMessage = "Notification rule '{ruleName}' has invalid severity '{severity}'; skipping rule")]
    public static partial IGenericMessage NotificationSeverityInvalid(ILogger<T> logger, string ruleName, string severity);

    /// <summary>
    /// Logs when an unexpected exception occurs during notification emission.
    /// </summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Warning, Message = "Unexpected error during notification emission for item '{executionItemId}'; execution result is unaffected", ClientMessage = "Unexpected error during notification emission for item '{executionItemId}'; execution result is unaffected")]
    public static partial IGenericMessage NotificationEmissionError(ILogger<T> logger, Guid executionItemId, Exception exception);

    // =============================================================================
    // Latest run of each pipeline (FDW-4350)
    // =============================================================================

    /// <summary>
    /// Logs when the chunk size the latest runs are read in is less than 1.
    /// </summary>
    [MessageLogging(EventId = 61150, Level = LogLevel.Critical, Message = "OperationsServiceTypes.LatestRunsChunkSize is {chunkSize}; the pieces the latest runs of pipelines are read in must hold at least 1 name, and the host states the size at registration", ClientMessage = "OperationsServiceTypes.LatestRunsChunkSize is {chunkSize}; the pieces the latest runs of pipelines are read in must hold at least 1 name, and the host states the size at registration")]
    public static partial IGenericMessage LatestRunsChunkSizeInvalid(ILogger<T> logger, int chunkSize);

    /// <summary>
    /// Logs when the tracker was built without a chunk size to read the latest runs in.
    /// </summary>
    [MessageLogging(EventId = 61151, Level = LogLevel.Error, Message = "The execution tracker was built without the chunk size the latest runs of pipelines are read in (OperationsServiceTypes.LatestRunsChunkSize); none is chosen for it", ClientMessage = "The execution tracker was built without the chunk size the latest runs of pipelines are read in (OperationsServiceTypes.LatestRunsChunkSize); none is chosen for it")]
    public static partial IGenericMessage LatestRunsChunkSizeNotStated(ILogger<T> logger);

    /// <summary>
    /// Logs when a pipeline name given for the latest runs is blank.
    /// </summary>
    [MessageLogging(EventId = 21152, Level = LogLevel.Warning, Message = "A pipeline name given for the latest runs is blank; every name must be stated", ClientMessage = "A pipeline name given for the latest runs is blank; every name must be stated")]
    public static partial IGenericMessage LatestRunsNameBlank(ILogger<T> logger);

    /// <summary>
    /// Logs when the newest run time of a pipeline comes back as something that is not a time.
    /// </summary>
    [MessageLogging(EventId = 61153, Level = LogLevel.Error, Message = "The newest run time of pipeline '{pipelineName}' came back as {valueType}, which is not a time", ClientMessage = "The newest run time of pipeline '{pipelineName}' came back as {valueType}, which is not a time")]
    public static partial IGenericMessage LatestRunTimeUnreadable(ILogger<T> logger, string pipelineName, string valueType);

    /// <summary>
    /// Logs when the id of a run row comes back as something that is not a Guid.
    /// </summary>
    [MessageLogging(EventId = 61157, Level = LogLevel.Error, Message = "The id of the latest run row of pipeline '{pipelineName}' came back as {valueType}, which is not a Guid", ClientMessage = "The id of the latest run row of pipeline '{pipelineName}' came back as {valueType}, which is not a Guid")]
    public static partial IGenericMessage LatestRunIdUnreadable(ILogger<T> logger, string pipelineName, string valueType);

    /// <summary>
    /// Logs the latest runs read.
    /// </summary>
    [MessageLogging(EventId = 11311, Level = LogLevel.Debug, Message = "Read the latest run of {found} of {asked} pipeline name(s) in {pieces} piece(s) of at most {chunkSize}")]
    public static partial IGenericMessage LatestRunsRead(ILogger<T> logger, int found, int asked, int pieces, int chunkSize);

    // =============================================================================
    // How far a caller reaches (FDW-8429, FDW-8194)
    // =============================================================================

    /// <summary>Logs, as the host starts, that a server setting widening what callers reach is on.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 11020, Level = LogLevel.Information, Message = "The reach of callers is widened: the server setting '{setting}' is on")]
    public static partial IGenericMessage ExecutionReachWidened(ILogger<T> logger, string setting);

    /// <summary>Logs that a reach setting's server row could not be read; the read's own failure is the cause.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 71006, Level = LogLevel.Error, Message = "The server setting '{setting}' could not be read, so what it decides (what a caller reaches, which tenant a run is recorded in) is not known; nothing is assumed for it", ClientMessage = "The server setting '{setting}' could not be read, so what it decides (what a caller reaches, which tenant a run is recorded in) is not known; nothing is assumed for it")]
    public static partial IGenericMessage ExecutionReachSettingUnread(ILogger<T> logger, string setting);

    /// <summary>Logs that the memberships of a principal could not be read; the read's own failure is the cause.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="principalId">The principal.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 71007, Level = LogLevel.Error, Message = "The memberships of '{principalId}' could not be read, so whether it is a member of the global tenant is not known", ClientMessage = "The memberships of '{principalId}' could not be read, so whether it is a member of the global tenant is not known")]
    public static partial IGenericMessage ExecutionReachMembershipUnread(ILogger<T> logger, Guid principalId);

    /// <summary>Logs that a reach setting's row states neither true nor false.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="value">What the row states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 61001, Level = LogLevel.Error, Message = "The server setting '{setting}' states '{value}', which is neither true nor false", ClientMessage = "The server setting '{setting}' states a value which is neither true nor false")]
    public static partial IGenericMessage ExecutionReachSettingNotTrueOrFalse(ILogger<T> logger, string setting, string value);

    /// <summary>Logs that a setting that needs memberships is on in a host that registers no reader of them.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 61002, Level = LogLevel.Critical,
        Message = "The server setting '{setting}' is on, but nothing registered IUserTenantsHeld, which says who is a member of the global tenant; register the Users service type, or turn the setting off", ClientMessage = "The server setting '{setting}' is on, but nothing registered IUserTenantsHeld, which says who is a member of the global tenant; register the Users service type, or turn the setting off")]
    public static partial IGenericMessage ExecutionReachMembershipsNotRegistered(ILogger<T> logger, string setting);

    /// <summary>Logs that the server setting that chooses the tenant of a person's manual trigger states a value that is none of the choices (FDW-8428).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="value">What the setting states.</param>
    /// <param name="choices">The choices there are, in order.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 61005, Level = LogLevel.Error,
        Message = "The server setting '{setting}' states '{value}', which is none of its choices ({choices}); the tenant of a manual trigger's run is not known, and nothing is assumed for it",
        ClientMessage = "The server setting that chooses the tenant of a manual trigger's run states a value that is not one of its choices; ask a platform administrator to correct it")]
    public static partial IGenericMessage ManualTriggerChoiceUnknown(ILogger<T> logger, string setting, string value, string choices);

    /// <summary>Logs that a reach setting has neither a server row nor a declared value.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 61003, Level = LogLevel.Error, Message = "The server setting '{setting}' has no row and the operations service option declares no value for it", ClientMessage = "The server setting '{setting}' has no row and the operations service option declares no value for it")]
    public static partial IGenericMessage ExecutionReachSettingNotDeclared(ILogger<T> logger, string setting);

    // =============================================================================
    // Execution subjects and their reads (FDW-9505)
    // =============================================================================

    /// <summary>Logs that an item whose type executes a configuration was created without stating it.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The item's name.</param>
    /// <param name="itemType">The item's type.</param>
    /// <param name="subjectKind">The kind of configuration the type executes.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 20032, Level = LogLevel.Error,
        Message = "Execution item '{name}' is a {itemType}, which executes a {subjectKind}, and states no {subjectKind} Id",
        ClientMessage = "The execution states no Id of the configuration it executes, and its type needs one.")]
    public static partial IGenericMessage ExecutionSubjectNotStated(ILogger<T> logger, string name, string itemType, string subjectKind);

    /// <summary>Logs that an item whose type executes no configuration of its own stated one.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The item's name.</param>
    /// <param name="itemType">The item's type.</param>
    /// <param name="subjectId">The Id it stated.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 20033, Level = LogLevel.Error,
        Message = "Execution item '{name}' is a {itemType}, which executes no configuration of its own, and states subject '{subjectId}'",
        ClientMessage = "The execution states the Id of a configuration, and its type executes none.")]
    public static partial IGenericMessage ExecutionSubjectNotTaken(ILogger<T> logger, string name, string itemType, Guid subjectId);

    /// <summary>Logs that a read of the items that ended in a window was asked for a window whose start is not before its end.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="itemType">The type of the items asked for.</param>
    /// <param name="from">The start of the window.</param>
    /// <param name="to">The end of the window.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 20031, Level = LogLevel.Error,
        Message = "The {itemType} items that ended from {from} to {to} were asked for: the window's start is not before its end",
        ClientMessage = "The window's start must be before its end.")]
    public static partial IGenericMessage ExecutionWindowInvalid(ILogger<T> logger, string itemType, DateTimeOffset from, DateTimeOffset to);

    /// <summary>Logs that a read of a subject's newest ended items was asked for fewer than one.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="itemType">The type of the items asked for.</param>
    /// <param name="count">The count asked for.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 20034, Level = LogLevel.Error,
        Message = "The newest {count} ended {itemType} items were asked for: the count must be at least 1",
        ClientMessage = "The number of executions to read must be at least 1.")]
    public static partial IGenericMessage ExecutionReadCountInvalid(ILogger<T> logger, string itemType, int count);

    /// <summary>Logs a read of a subject's items and how many it found.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="read">The read: Running, NewestEnded, Last or EndedBetween.</param>
    /// <param name="itemType">The type of the items.</param>
    /// <param name="subjectId">The subject read, or null for every subject.</param>
    /// <param name="count">How many items it found.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 11021, Level = LogLevel.Trace, Message = "{read} read {count} {itemType} item(s) of subject '{subjectId}'")]
    public static partial IGenericMessage ExecutionItemsRead(ILogger<T> logger, string read, string itemType, Guid? subjectId, int count);
    /// <summary>Logs that an item was asked to start in a terminal state (FDW-9639): an item is started, and ends by a close.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The item's name.</param>
    /// <param name="state">The starting state asked for.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 29639, Level = LogLevel.Error,
        Message = "Execution item '{name}' was asked to start in '{state}', a terminal state; an item starts in a state that does not end it",
        ClientMessage = "An execution cannot start in a state that ends it.")]
    public static partial IGenericMessage ExecutionStartingStateTerminal(ILogger<T> logger, string name, string state);

    /// <summary>
    /// Logs that a held item was asked to end with no end time stated (FDW-9639): the caller states when the item ended, as its end is written after it, and
    /// the tracker never stands the time of the write in for it.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionItemId">The item.</param>
    /// <param name="state">The terminal state asked for.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 29640, Level = LogLevel.Error,
        Message = "Execution item '{executionItemId}' was asked to end '{state}' with no end time; the caller states when the item ended", ClientMessage = "Execution item '{executionItemId}' was asked to end '{state}' with no end time; the caller states when the item ended")]
    public static partial IGenericMessage ExecutionEndTimeNotStated(ILogger<T> logger, Guid executionItemId, string state);

    /// <summary>
    /// Logs that a held item was not changed because another writer moved it from the state the caller holds (FDW-9639): the change is refused, never
    /// written over the other.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionItemId">The item.</param>
    /// <param name="heldState">The state the caller holds.</param>
    /// <param name="newState">The state the caller asked for.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 49639, Level = LogLevel.Warning,
        Message = "Execution item '{executionItemId}' was not moved from '{heldState}' to '{newState}': it is no longer in '{heldState}', another writer moved it first", ClientMessage = "Execution item '{executionItemId}' was not moved from '{heldState}' to '{newState}': it is no longer in '{heldState}', another writer moved it first")]
    public static partial IGenericMessage ExecutionStateMoved(ILogger<T> logger, Guid executionItemId, string heldState, string newState);

    /// <summary>Logs that another writer took an event number of an item first, so its events are written again after the newest number (FDW-9639).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionItemId">The item.</param>
    /// <param name="firstNumber">The first number the batch took.</param>
    /// <param name="nextNumber">The number the batch is written from now.</param>
    /// <param name="attempt">The attempt that found the number taken.</param>
    /// <param name="attempts">How many attempts the Operations option declares.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 49640, Level = LogLevel.Warning,
        Message = "Event number {firstNumber} of execution item '{executionItemId}' was taken by another writer (attempt {attempt} of {attempts}); the events are written again from {nextNumber}", ClientMessage = "Event number {firstNumber} of execution item '{executionItemId}' was taken by another writer (attempt {attempt} of {attempts}); the events are written again from {nextNumber}")]
    public static partial IGenericMessage ExecutionEventNumberTaken(ILogger<T> logger, Guid executionItemId, int firstNumber, int nextNumber, int attempt, int attempts);

    /// <summary>Logs that the events of an item were not written because other writers took their numbers on every attempt (FDW-9639).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionItemId">The item.</param>
    /// <param name="attempts">How many attempts were made: the Operations option's ExecutionEventAttempts.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 49641, Level = LogLevel.Error,
        Message = "The events of execution item '{executionItemId}' were not written: other writers took their numbers on each of {attempts} attempt(s)", ClientMessage = "The events of execution item '{executionItemId}' were not written: other writers took their numbers on each of {attempts} attempt(s)")]
    public static partial IGenericMessage ExecutionEventNumbersSpent(ILogger<T> logger, Guid executionItemId, int attempts);

    /// <summary>Logs that the store ended the write of an item's records as a deadlock victim, and that the whole unit is written again.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionItemId">The item; of a batch, its first.</param>
    /// <param name="attempt">The attempt that was the victim.</param>
    /// <param name="attempts">How many attempts are made: the Operations option's ExecutionEventAttempts.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 49642, Level = LogLevel.Warning,
        Message = "The records of execution item '{executionItemId}' were the victim of a deadlock (attempt {attempt} of {attempts}); nothing of them was kept, and they are written again",
        ClientMessage = "The records of execution item '{executionItemId}' were the victim of a deadlock (attempt {attempt} of {attempts}); nothing of them was kept, and they are written again")]
    public static partial IGenericMessage ExecutionRecordsWrittenAgain(ILogger<T> logger, Guid executionItemId, int attempt, int attempts);

    /// <summary>Logs that the records of a change of an item could not be written (FDW-9639): its transaction was rolled back, so none of them was kept.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionItemId">The item.</param>
    /// <param name="step">What could not be done: opening the transaction, writing the item, writing its events or committing.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 79639, Level = LogLevel.Error,
        Message = "The records of execution item '{executionItemId}' were not written: {step} failed, and nothing of the change was kept", ClientMessage = "The records of execution item '{executionItemId}' were not written: {step} failed, and nothing of the change was kept")]
    public static partial IGenericMessage ExecutionRecordsNotWritten(ILogger<T> logger, Guid executionItemId, string step);

    /// <summary>Logs a batch of events written on an item in one insert (FDW-9639).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionItemId">The item.</param>
    /// <param name="count">How many events were written.</param>
    /// <param name="firstNumber">The number of the first.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 19639, Level = LogLevel.Debug, Message = "Recorded {count} event(s) on execution item '{executionItemId}' from number {firstNumber}")]
    public static partial IGenericMessage ExecutionEventsRecorded(ILogger<T> logger, Guid executionItemId, int count, int firstNumber);
}
